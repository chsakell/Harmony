using Harmony.Api.IntegrationTests.Identity;
using Microsoft.Extensions.Hosting;
using Shouldly;
using Xunit;

namespace Harmony.Api.IntegrationTests.Harness
{
    /// <summary>
    /// Each Api host keeps its own log entries while other hosts start and stop in the same process (spec #44,
    /// NFR-308). The log tests of the run's shared host run in parallel with the "Separate hosts" classes, so an entry
    /// that went to another host's capture, or nowhere, would make them fail only sometimes.
    /// </summary>
    [Collection(SeparateHosts.Name)]
    public class CapturedLogsTests(ApiTestHost host)
    {
        [Theory]
        [Trait("Requirement", "NFR-308")]
        [InlineData("started")]
        [InlineData("failed to start")]
        public async Task SharedHostLogs_AfterAnotherHost_StillCaptured(string other)
        {
            var api = await host.GetAsync();
            var user = await TestUsers.CreateAsync(api.Services, "logcapture");
            using var client = api.CreateClient();

            if (other == "started")
            {
                _ = api.CreateFactory(Environments.Development).Services;
            }
            else
            {
                var failing = api.CreateFactory(Environments.Production, settings => settings.Remove("IdentityConfiguration:SigningKey"));
                Should.Throw<Exception>(() => failing.Services);
            }

            await client.ShouldFailGenericallyAsync(user.Email, "wrong-password");

            api.Logs.Entries.ShouldContain(entry => entry.Message.Contains(user.Id), $"the shared host's sign-in log, after another host {other}");
        }
    }
}
