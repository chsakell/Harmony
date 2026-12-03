using System.Net.Http.Json;
using Harmony.Api.IntegrationTests.Harness;
using Harmony.Shared.Wrapper;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Shouldly;
using Xunit;

namespace Harmony.Api.IntegrationTests.Identity
{
    /// <summary>
    /// In Development without a key, the Api signs with a random key made at startup, so a restart refuses tokens
    /// issued before it (spec #44, FR-303, NFR-308).
    /// </summary>
    [Collection(SeparateHosts.Name)]
    public class DevelopmentKeyTests(ApiTestHost host)
    {
        private const string SigningKeySetting = "IdentityConfiguration:SigningKey";

        [Fact]
        [Trait("Requirement", "FR-303")]
        [Trait("Requirement", "NFR-308")]
        public async Task Start_DevelopmentWithoutKey_SignsInAndOldTokenRefusedAfterRestart()
        {
            var api = await host.GetAsync();
            var first = api.CreateFactory(Environments.Development, settings => settings.Remove(SigningKeySetting));
            var user = await TestUsers.CreateAsync(first.Services, "devkey");
            using var firstClient = first.CreateApiClient();
            var token = (await firstClient.SignInAsync(user)).Token;

            using var before = first.CreateApiClient(token);
            using var accepted = await before.GetAsync("api/identity/account", TestContext.Current.CancellationToken);
            ((int)accepted.StatusCode).ShouldBe(200);
            first.Logs.Entries
                .Where(entry => entry.Level == LogLevel.Warning && entry.Message.Contains(SigningKeySetting))
                .ShouldHaveSingleItem();

            var restarted = api.CreateFactory(Environments.Development, settings => settings.Remove(SigningKeySetting),
                databaseName: first.DatabaseName);
            using var after = restarted.CreateApiClient(token);
            using var refused = await after.GetAsync("api/identity/account", TestContext.Current.CancellationToken);

            ((int)refused.StatusCode).ShouldBe(401);
            var result = await refused.Content.ReadFromJsonAsync<Result>(TestContext.Current.CancellationToken);
            result.ShouldNotBeNull().Messages.ShouldBe(["You are not Authorized."]);
        }
    }
}
