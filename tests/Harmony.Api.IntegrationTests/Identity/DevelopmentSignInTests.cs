using Harmony.Api.IntegrationTests.Harness;
using Harmony.Shared.Constants.User;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace Harmony.Api.IntegrationTests.Identity
{
    /// <summary>Sign-in on a Development host, which seeds the demo accounts (spec #44).</summary>
    [Collection(SeparateHosts.Name)]
    public class DevelopmentSignInTests(ApiTestHost host)
    {
        [Fact]
        [Trait("Requirement", "FR-316")]
        public async Task PublishedPassword_Development_Succeeds()
        {
            var api = await host.GetAsync();
            var development = api.CreateFactory(Environments.Development);
            using var client = development.CreateApiClient();

            var admin = new TestUser(string.Empty, "administrator", "admin@harmony.com", "John", "Smith", [])
            {
                Password = UserConstants.DefaultPassword,
            };

            await client.SignInAsync(admin);
        }
    }
}
