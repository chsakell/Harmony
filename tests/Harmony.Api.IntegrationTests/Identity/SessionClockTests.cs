using Harmony.Api.IntegrationTests.Harness;
using Shouldly;
using Xunit;

namespace Harmony.Api.IntegrationTests.Identity
{
    /// <summary>
    /// Session expiry over days (spec #44, FR-324, FR-325, FR-328, NFR-305). Each test runs its own host, whose
    /// services read time from a <see cref="TestClock"/> the test moves.
    /// </summary>
    [Collection(SeparateHosts.Name)]
    public class SessionClockTests(ApiTestHost host)
    {
        [Fact]
        [Trait("Requirement", "FR-324")]
        public async Task Renew_Idle7DaysPlus1Minute_RefusedAndEnded()
        {
            var api = await host.GetAsync();
            var clock = new TestClock();
            var factory = api.CreateFactory(HarmonyApiFactory.EnvironmentName, clock: clock);
            var user = await TestUsers.CreateAsync(factory.Services, "idle");
            using var client = factory.CreateApiClient();
            var signedIn = await client.SignInAsync(user);

            clock.Advance(TimeSpan.FromDays(7) + TimeSpan.FromMinutes(1));
            var refused = await SessionTests.RenewAsync(client, signedIn);

            refused.Succeeded.ShouldBeFalse();
            refused.Messages.ShouldBe(["Invalid Client Token."]);
            (await SessionTests.SessionCountAsync(factory.Services, user.Id)).ShouldBe(0, "the idle session ends");
            (await SessionTests.RenewAsync(client, signedIn)).Succeeded.ShouldBeFalse("a later renewal is refused too");
        }

        [Fact]
        [Trait("Requirement", "FR-325")]
        public async Task Renew_Absolute30DaysPlus1Minute_Refused()
        {
            var api = await host.GetAsync();
            var clock = new TestClock();
            var factory = api.CreateFactory(HarmonyApiFactory.EnvironmentName, clock: clock);
            var user = await TestUsers.CreateAsync(factory.Services, "absolute");
            using var client = factory.CreateApiClient();
            var tokens = await client.SignInAsync(user);

            for (var day = 1; day < 30; day++)
            {
                clock.Advance(TimeSpan.FromDays(1));
                var renewed = await SessionTests.RenewAsync(client, tokens);
                renewed.Succeeded.ShouldBeTrue($"day {day}: renewing every day keeps the idle window open");
                tokens = renewed.Data;
            }

            clock.Advance(TimeSpan.FromDays(1) + TimeSpan.FromMinutes(1));
            var refused = await SessionTests.RenewAsync(client, tokens);

            refused.Succeeded.ShouldBeFalse("renewal never extends the absolute expiry");
            (await SessionTests.SessionCountAsync(factory.Services, user.Id)).ShouldBe(0);
        }

        [Fact]
        [Trait("Requirement", "FR-328")]
        [Trait("Requirement", "NFR-305")]
        public async Task Restart_ExpiredSession_Deleted()
        {
            var api = await host.GetAsync();
            var clock = new TestClock();
            var factory = api.CreateFactory(HarmonyApiFactory.EnvironmentName, clock: clock);
            var user = await TestUsers.CreateAsync(factory.Services, "restart");
            using var client = factory.CreateApiClient();
            await client.SignInAsync(user);
            (await SessionTests.SessionCountAsync(factory.Services, user.Id)).ShouldBe(1);

            clock.Advance(TimeSpan.FromDays(8));
            var restarted = api.CreateFactory(HarmonyApiFactory.EnvironmentName, databaseName: factory.DatabaseName, clock: clock);

            (await SessionTests.SessionCountAsync(restarted.Services, user.Id)).ShouldBe(0);
        }
    }
}
