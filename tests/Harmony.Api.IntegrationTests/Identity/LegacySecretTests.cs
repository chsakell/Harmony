using System.Net.Http.Json;
using System.Security.Cryptography;
using Harmony.Api.IntegrationTests.Harness;
using Harmony.Shared.Wrapper;
using Microsoft.Extensions.Logging;
using Shouldly;
using Xunit;

namespace Harmony.Api.IntegrationTests.Identity
{
    /// <summary>
    /// <c>AppConfiguration:Secret</c>, the old key setting, is ignored and named once in a Warning (spec #44, FR-309,
    /// NFR-308).
    /// </summary>
    [Collection(SeparateHosts.Name)]
    public class LegacySecretTests(ApiTestHost host)
    {
        [Fact]
        [Trait("Requirement", "FR-309")]
        [Trait("Requirement", "NFR-308")]
        public async Task Start_WithAppConfigurationSecret_TokenSignedWithItGets401()
        {
            var api = await host.GetAsync();
            var legacy = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
            var factory = api.CreateFactory(HarmonyApiFactory.EnvironmentName, settings => settings["AppConfiguration:Secret"] = legacy);
            var user = await TestUsers.CreateAsync(factory.Services, "legacy");

            using var legacyClient = factory.CreateApiClient(TestTokens.ForKey(user, legacy));
            using var refused = await legacyClient.GetAsync("api/identity/account", TestContext.Current.CancellationToken);
            using var keyClient = factory.CreateApiClient(TestTokens.ForKey(user, api.SigningKey));
            using var accepted = await keyClient.GetAsync("api/identity/account", TestContext.Current.CancellationToken);

            ((int)refused.StatusCode).ShouldBe(401);
            var result = await refused.Content.ReadFromJsonAsync<Result>(TestContext.Current.CancellationToken);
            result.ShouldNotBeNull().Messages.ShouldBe(["You are not Authorized."]);
            ((int)accepted.StatusCode).ShouldBe(200, "the configured IdentityConfiguration:SigningKey signs and validates");
            var warning = factory.Logs.Entries
                .Where(entry => entry.Level == LogLevel.Warning && entry.Message.Contains("AppConfiguration:Secret"))
                .ShouldHaveSingleItem();
            warning.Message.ShouldContain("IdentityConfiguration:SigningKey");
            factory.Logs.Entries.ShouldNotContain(entry => entry.Message.Contains(legacy), "no log may hold the old key");
        }
    }
}
