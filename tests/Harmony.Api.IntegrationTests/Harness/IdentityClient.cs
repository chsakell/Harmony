using System.Net.Http.Json;
using Harmony.Application.Requests.Identity;
using Harmony.Application.Responses;
using Harmony.Shared.Wrapper;
using Shouldly;
using Xunit;

namespace Harmony.Api.IntegrationTests.Harness
{
    /// <summary>Calls the two anonymous token endpoints the way the client does (spec #44).</summary>
    public static class IdentityClient
    {
        public const string SignInPath = "api/identity/token";

        public const string RefreshPath = "api/identity/token/refresh";

        /// <summary>Sends a sign-in; the caller checks the status and the result.</summary>
        public static Task<HttpResponseMessage> PostSignInAsync(this HttpClient client, string email, string password) =>
            client.PostAsJsonAsync(SignInPath, new TokenRequest { Email = email, Password = password },
                TestContext.Current.CancellationToken);

        /// <summary>Signs <paramref name="user"/> in and returns the tokens; fails the test if the sign-in fails.</summary>
        public static async Task<TokenResponse> SignInAsync(this HttpClient client, TestUser user)
        {
            using var response = await client.PostSignInAsync(user.Email, user.Password);

            ((int)response.StatusCode).ShouldBe(200);
            var result = await response.Content.ReadFromJsonAsync<Result<TokenResponse>>(TestContext.Current.CancellationToken);
            result.ShouldNotBeNull().Succeeded.ShouldBeTrue(string.Join("; ", result.Messages));
            return result.Data;
        }

        /// <summary>Sends a renewal; the caller checks the status and the result.</summary>
        public static Task<HttpResponseMessage> PostRefreshAsync(this HttpClient client, string? token, string? refreshToken) =>
            client.PostAsJsonAsync(RefreshPath, new RefreshTokenRequest { Token = token, RefreshToken = refreshToken },
                TestContext.Current.CancellationToken);
    }
}
