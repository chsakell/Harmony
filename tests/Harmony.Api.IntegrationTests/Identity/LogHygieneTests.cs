using System.Net.Http.Json;
using Harmony.Api.IntegrationTests.Harness;
using Harmony.Application.Responses;
using Harmony.Shared.Wrapper;
using Microsoft.Extensions.Hosting;
using Shouldly;
using Xunit;

namespace Harmony.Api.IntegrationTests.Identity
{
    /// <summary>
    /// No secret, and not the email submitted for an unknown account, reaches the logs (spec #44, NFR-303). The host runs
    /// outside Development, as deployed. The startup case starts its own host, so the class is in "Separate hosts".
    /// </summary>
    [Collection(SeparateHosts.Name)]
    public class LogHygieneTests(ApiTestHost host)
    {
        [Fact]
        [Trait("Requirement", "NFR-303")]
        public async Task SignInRenewalRefusalStartupError_LogNoSecretsOrUnknownEmail()
        {
            var api = await host.GetAsync();
            var user = await TestUsers.CreateAsync(api.Services, "hygiene");
            using var client = api.CreateClient();
            var unique = Guid.NewGuid().ToString("N");
            var unknownEmail = $"Unknown{unique}@Matrix.Test";
            var unknownPassword = $"unknown-password-{unique}";
            var wrongPassword = $"wrong-password-{unique}";

            await client.ShouldFailGenericallyAsync(unknownEmail, unknownPassword);
            await client.ShouldFailGenericallyAsync(user.Email, wrongPassword);
            var signedIn = await client.SignInAsync(user);
            TokenResponse renewed;
            using (var renewal = await client.PostRefreshAsync(signedIn.Token, signedIn.RefreshToken))
            {
                var result = await renewal.Content.ReadFromJsonAsync<Result<TokenResponse>>(TestContext.Current.CancellationToken);
                renewed = result.ShouldNotBeNull().Data.ShouldNotBeNull();
            }

            using (var refused = await client.PostRefreshAsync(signedIn.Token, signedIn.RefreshToken))
            {
                var result = await refused.Content.ReadFromJsonAsync<Result<TokenResponse>>(TestContext.Current.CancellationToken);
                result.ShouldNotBeNull().Succeeded.ShouldBeFalse();
            }

            var shortKey = $"short-key-{unique[..8]}";
            var failing = api.CreateFactory(Environments.Production, settings => settings["IdentityConfiguration:SigningKey"] = shortKey);
            Should.Throw<Exception>(() => failing.Services);

            string[] secrets =
            [
                unknownEmail, unknownPassword, wrongPassword, user.Password, signedIn.Token, signedIn.RefreshToken,
                renewed.Token, renewed.RefreshToken, api.SigningKey, shortKey,
            ];
            var leaks = api.Logs.Entries.Concat(failing.Logs.Entries)
                .SelectMany(entry => secrets
                    .Where(secret => Text(entry).Contains(secret, StringComparison.OrdinalIgnoreCase))
                    .Select(secret => $"{entry.Category} ({entry.Level}) holds {Describe(secret, secrets)}: {entry.Message}"))
                .ToList();

            leaks.ShouldBeEmpty();
        }

        private static string Text(LogEntry entry) =>
            string.Join("\n", entry.Values.Values.Select(value => value?.ToString()).Prepend(entry.Message));

        private static string Describe(string secret, string[] secrets) =>
            new[]
            {
                "the unknown email", "the unknown account's password", "the wrong password", "the password", "the access token",
                "the renewal token", "the renewed access token", "the renewed renewal token", "the signing key", "the short key",
            }[Array.IndexOf(secrets, secret)];
    }
}
