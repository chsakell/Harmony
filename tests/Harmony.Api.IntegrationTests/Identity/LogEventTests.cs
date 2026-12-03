using Harmony.Api.IntegrationTests.Harness;
using Harmony.Shared.Constants.User;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Shouldly;
using Xunit;

namespace Harmony.Api.IntegrationTests.Identity
{
    /// <summary>
    /// The sign-in events the Api logs and at which level (spec #44, NFR-308). The rate-limit refusal, the Development
    /// key and the ignored legacy secret are checked where they happen: <c>RateLimitTests</c>, <c>DevelopmentKeyTests</c>
    /// and <c>LegacySecretTests</c>. The replacement case starts its own hosts, so the class is in "Separate hosts".
    /// </summary>
    [Collection(SeparateHosts.Name)]
    public class LogEventTests(ApiTestHost host)
    {
        private const string IdentityCategory = "Harmony.Infrastructure.Services.Identity.IdentityService";

        [Fact]
        [Trait("Requirement", "NFR-308")]
        public async Task SignInEvents_LoggedAtStatedLevels()
        {
            var api = await host.GetAsync();
            var failing = await TestUsers.CreateAsync(api.Services, "logfailed");
            var locking = await TestUsers.CreateAsync(api.Services, "loglocked");
            var published = await TestUsers.CreateAsync(api.Services, "logpublished");
            await SignInTests.SetPasswordHashAsync(api.Services, published.Id, UserConstants.DefaultPassword);
            using var client = api.CreateClient();

            await client.ShouldFailGenericallyAsync(failing.Email, "wrong-password");
            await client.ShouldFailGenericallyAsync($"unknown{Guid.NewGuid():N}@matrix.test", "any-password");
            for (var attempt = 1; attempt <= 5; attempt++)
            {
                await client.ShouldFailGenericallyAsync(locking.Email, "wrong-password");
            }

            await client.ShouldFailGenericallyAsync(published.Email, UserConstants.DefaultPassword);

            var identity = api.Logs.Entries.Where(entry => entry.Category == IdentityCategory).ToList();
            identity.ShouldContain(entry => entry.Level == LogLevel.Information && entry.Message.Contains(failing.Id), "failed sign-in");
            identity.ShouldContain(entry => entry.Level == LogLevel.Information && entry.Message.Contains("unknown account"), "unknown account");
            identity.ShouldContain(entry => entry.Level == LogLevel.Warning && entry.Message.Contains(locking.Id) && entry.Message.Contains("locked"), "lock");
            identity.ShouldContain(entry => entry.Level == LogLevel.Warning && entry.Message.Contains(published.Id) && entry.Message.Contains("published"),
                "published-password sign-in");
            identity.ShouldNotContain(entry => entry.Message.Contains(failing.Email, StringComparison.OrdinalIgnoreCase), "no sign-in log names the email");

            var upgraded = await SeedingTests.UpgradedInstallAsync(api);
            var admin = await SeedingTests.UserAsync(upgraded, SeedingTests.AdminEmail);
            var production = api.CreateFactory(Environments.Production, SeedingTests.WithAdminAsInitial, databaseName: upgraded.DatabaseName);
            _ = production.Services;
            production.Logs.Entries.ShouldContain(entry => entry.Level == LogLevel.Warning && entry.Message.Contains(admin.Id)
                && entry.Message.Contains("Replaced the published password"), "password replaced at startup");
        }
    }
}
