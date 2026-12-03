using Harmony.Api.IntegrationTests.Authorization;
using Harmony.Api.IntegrationTests.Harness;
using Shouldly;
using Xunit;

namespace Harmony.Api.IntegrationTests.Identity
{
    /// <summary>
    /// #44 adds no anonymous REST endpoint: the six public ones stay the only actions with <c>[AllowAnonymous]</c>
    /// (spec #44, NFR-307). The authorization matrix proves every other action answers 401 without a login.
    /// </summary>
    public class AnonymousEndpointsTests(ApiTestHost host)
    {
        [Fact]
        [Trait("Requirement", "NFR-307")]
        public async Task RestActions_AllowAnonymous_AreTheSixPublicEndpoints()
        {
            var api = await host.GetAsync();

            var anonymous = api.Discovery().Actions
                .Where(action => action.AllowAnonymous)
                .Select(action => $"{action.Method} {action.Route}")
                .Order(StringComparer.Ordinal)
                .ToList();

            anonymous.ShouldBe(
            [
                "GET api/identity/user/confirm-email",
                "POST api/identity/token",
                "POST api/identity/token/refresh",
                "POST api/identity/user",
                "POST api/identity/user/forgot-password",
                "POST api/identity/user/reset-password",
            ]);
        }
    }
}
