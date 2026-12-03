using System.Security.Cryptography;
using System.Text.Json;
using Harmony.Api.IntegrationTests.Harness;
using Harmony.Application.Responses;
using Harmony.Shared.Wrapper;
using Shouldly;
using Xunit;

namespace Harmony.Api.IntegrationTests.Identity
{
    /// <summary>
    /// An anonymous endpoint ignores a bad bearer token and writes only its own response (spec #44, FR-307). The
    /// client sends its expired access token in the header when it renews.
    /// </summary>
    public class AnonymousWithBadTokenTests(ApiTestHost host)
    {
        [Fact]
        [Trait("Requirement", "FR-307")]
        public async Task Refresh_ExpiredBearer_ReturnsOnlyRenewalAnswer()
        {
            var api = await host.GetAsync();
            var user = await TestUsers.CreateAsync(api.Services, "anonexpired");

            await RenewWithBearerAsync(api, user, api.Tokens.For(user, DateTime.UtcNow.AddMinutes(-5)));
        }

        [Fact]
        [Trait("Requirement", "FR-307")]
        public async Task Refresh_InvalidBearer_ReturnsOnlyRenewalAnswer()
        {
            var api = await host.GetAsync();
            var user = await TestUsers.CreateAsync(api.Services, "anoninvalid");
            var otherKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));

            await RenewWithBearerAsync(api, user, TestTokens.ForKey(user, otherKey));
        }

        private static async Task RenewWithBearerAsync(ApiTestHost api, TestUser user, string bearer)
        {
            using var anonymous = api.CreateClient();
            var signedIn = await anonymous.SignInAsync(user);
            using var client = api.CreateClient(bearer);

            using var response = await client.PostRefreshAsync(signedIn.Token, signedIn.RefreshToken);

            ((int)response.StatusCode).ShouldBe(200);
            var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            var result = JsonSerializer.Deserialize<Result<TokenResponse>>(body, JsonSerializerOptions.Web)
                .ShouldNotBeNull($"the body must be one renewal answer: {body}");
            result.Succeeded.ShouldBeTrue(string.Join("; ", result.Messages));
            result.Data.Token.ShouldNotBeNullOrEmpty();
            result.Data.RefreshToken.ShouldNotBeNullOrEmpty();
        }
    }
}
