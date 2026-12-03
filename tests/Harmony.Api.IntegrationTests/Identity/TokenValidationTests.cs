using System.Net.Http.Json;
using System.Security.Cryptography;
using Harmony.Api.IntegrationTests.Harness;
using Harmony.Shared.Wrapper;
using Shouldly;
using Xunit;

namespace Harmony.Api.IntegrationTests.Identity
{
    /// <summary>
    /// A bearer token the Api did not issue gets 401 "You are not Authorized.", never a 500 or an exception text
    /// (spec #44, FR-306, FR-353, NFR-301). <c>GET api/identity/account</c> requires login.
    /// </summary>
    public class TokenValidationTests(ApiTestHost host)
    {
        private const string Account = "api/identity/account";

        /// <summary>FR-306 (a) to (f), plus (b) and (c) when also expired ("also when the token is expired as well").</summary>
        public static TheoryData<string> BadTokens =>
        [
            "a: published key",
            "b: other issuer",
            "c: other audience",
            "d: alg none",
            "e: truncated",
            "f: expired, other key",
            "b: other issuer, expired",
            "c: other audience, expired",
        ];

        /// <summary>FR-353 checks every FR-306 token and an expired token the Api did issue.</summary>
        public static TheoryData<string> RefusedTokens
        {
            get
            {
                var tokens = new TheoryData<string>();
                foreach (var kind in BadTokens)
                {
                    tokens.Add(kind);
                }

                tokens.Add("expired");
                return tokens;
            }
        }

        [Theory]
        [Trait("Requirement", "FR-306")]
        [Trait("Requirement", "NFR-301")]
        [MemberData(nameof(BadTokens))]
        public async Task Account_BadToken_Returns401NotAuthorized(string kind)
        {
            var api = await host.GetAsync();
            using var client = api.CreateClient(Token(api, kind));

            using var response = await client.GetAsync(Account, TestContext.Current.CancellationToken);

            ((int)response.StatusCode).ShouldBe(401);
            var result = await response.Content.ReadFromJsonAsync<Result>(TestContext.Current.CancellationToken);
            result.ShouldNotBeNull().Messages.ShouldBe(["You are not Authorized."]);
        }

        [Theory]
        [Trait("Requirement", "FR-353")]
        [MemberData(nameof(RefusedTokens))]
        public async Task Account_BadToken_BodyHasNoExceptionText(string kind)
        {
            var api = await host.GetAsync();
            using var client = api.CreateClient(Token(api, kind));

            using var response = await client.GetAsync(Account, TestContext.Current.CancellationToken);

            ((int)response.StatusCode).ShouldBe(401);
            var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            body.ShouldNotContain("Exception");
            body.ShouldNotContain(" at ");
            body.ShouldNotContain("IDX", Case.Sensitive, "IdentityModel's error codes come from exception messages");
        }

        private static string Token(ApiTestHost api, string kind)
        {
            var user = api.Owner;
            var past = DateTime.UtcNow.AddMinutes(-5);
            var otherKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));

            return kind switch
            {
                "a: published key" => TestTokens.ForKey(user, Published.SigningKey),
                "b: other issuer" => TestTokens.ForKey(user, api.SigningKey, issuer: "someone-else"),
                "c: other audience" => TestTokens.ForKey(user, api.SigningKey, audience: "someone-else"),
                "d: alg none" => TestTokens.Unsigned(api.Tokens.For(user)),
                "e: truncated" => api.Tokens.For(user)[..^10],
                "f: expired, other key" => TestTokens.ForKey(user, otherKey, past),
                "b: other issuer, expired" => TestTokens.ForKey(user, api.SigningKey, past, issuer: "someone-else"),
                "c: other audience, expired" => TestTokens.ForKey(user, api.SigningKey, past, audience: "someone-else"),
                "expired" => api.Tokens.For(user, past),
                _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
            };
        }
    }
}
