using Harmony.Api.IntegrationTests.Harness;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace Harmony.Api.IntegrationTests.Identity
{
    /// <summary>
    /// A bad identity setting stops the Api's own startup right after it is built: before it migrates the database
    /// and before it listens (spec #44, FR-301, FR-302, FR-352, NFR-308). Each case runs a separate host on a new
    /// database, so "the database does not exist" proves the Api stopped before migrating.
    /// </summary>
    [Collection(SeparateHosts.Name)]
    public class StartupConfigurationTests(ApiTestHost host)
    {
        private const string SigningKeySetting = "IdentityConfiguration:SigningKey";

        [Fact]
        [Trait("Requirement", "FR-301")]
        [Trait("Requirement", "NFR-308")]
        public async Task Start_ProductionWithoutKey_StopsBeforeListening()
        {
            var api = await host.GetAsync();
            var factory = api.CreateFactory(Environments.Production, settings => settings.Remove(SigningKeySetting));

            var failures = StartupFailures(factory);

            failures.ShouldContain(failure => failure.Contains(SigningKeySetting));
            CriticalEntries(factory).ShouldHaveSingleItem().Message.ShouldContain(SigningKeySetting);
            (await api.DatabaseExistsAsync(factory.DatabaseName)).ShouldBeFalse("the Api must stop before it migrates");
        }

        [Theory]
        [Trait("Requirement", "FR-302")]
        [Trait("Requirement", "FR-352")]
        [Trait("Requirement", "NFR-308")]
        [InlineData("Development", "short")]
        [InlineData("Production", "short")]
        [InlineData("Development", "published")]
        [InlineData("Production", "published")]
        public async Task Start_ShortOrPublishedKey_StopsInEveryEnvironment(string environment, string kind)
        {
            var api = await host.GetAsync();
            var key = kind == "short" ? "a-key-of-thirty-one-bytes-00000" : Published.SigningKey;
            var factory = api.CreateFactory(environment, settings => settings[SigningKeySetting] = key);

            var failures = StartupFailures(factory);

            var expected = kind == "short" ? "32 bytes" : "published";
            failures.ShouldContain(failure => failure.Contains(SigningKeySetting) && failure.Contains(expected));
            CriticalEntries(factory).ShouldHaveSingleItem().Message.ShouldContain(expected);
            factory.Logs.Entries.ShouldNotContain(entry => entry.Message.Contains(key), "no log may hold the key");
            (await api.DatabaseExistsAsync(factory.DatabaseName)).ShouldBeFalse("the Api must stop before it migrates");
        }

        /// <summary>Starts the host, which must fail, and returns the validation failures it stopped with.</summary>
        private static IReadOnlyList<string> StartupFailures(HarmonyApiFactory factory)
        {
            var exception = Should.Throw<Exception>(() => factory.Services);

            for (var current = exception; current is not null; current = current.InnerException)
            {
                if (current is OptionsValidationException validation)
                {
                    return [.. validation.Failures];
                }
            }

            throw new ShouldAssertException($"The host stopped with {exception.GetType().Name}, not an OptionsValidationException: {exception.Message}");
        }

        private static List<LogEntry> CriticalEntries(HarmonyApiFactory factory) =>
            factory.Logs.Entries.Where(entry => entry.Level == LogLevel.Critical).ToList();
    }
}
