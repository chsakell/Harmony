using System.IdentityModel.Tokens.Jwt;
using Harmony.Api.IntegrationTests.Harness;
using Microsoft.IdentityModel.Tokens;
using Shouldly;
using Xunit;

namespace Harmony.Api.IntegrationTests.Identity
{
    /// <summary>What a sign-in through <c>POST api/identity/token</c> returns (spec #44).</summary>
    public class SignInTests(ApiTestHost host)
    {
        [Fact]
        [Trait("Requirement", "FR-305")]
        public async Task Token_SignIn_HasIssuerAudienceHs256()
        {
            var api = await host.GetAsync();
            var user = await TestUsers.CreateAsync(api.Services, "signin");
            using var client = api.CreateClient();

            var tokens = await client.SignInAsync(user);

            var token = new JwtSecurityTokenHandler().ReadJwtToken(tokens.Token);
            token.Issuer.ShouldBe(TestTokens.Issuer);
            token.Audiences.ShouldBe([TestTokens.Audience]);
            token.Header.Alg.ShouldBe(SecurityAlgorithms.HmacSha256);
        }
    }
}
