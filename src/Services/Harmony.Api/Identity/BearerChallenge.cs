using Harmony.Application.Configurations;
using Harmony.Application.Contracts.Services.Identity;
using Harmony.Infrastructure.Services.Identity;
using Harmony.Shared.Constants.Application;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Harmony.Api.Identity
{
    /// <summary>
    /// Chooses the message of the 401 that answers a request without a valid login (spec #44, FR-306, FR-320).
    /// </summary>
    internal static class BearerChallenge
    {
        internal const string NotAuthorized = "You are not Authorized.";

        internal const string Expired = "The Token is expired.";

        /// <summary>
        /// "The Token is expired." only for a token this Api issued that has merely expired; anything else, including
        /// an expired token with another key, issuer, audience or algorithm, is "You are not Authorized." The token
        /// handler checks the lifetime before the issuer and audience, so an expiry failure alone does not prove the
        /// rest: the token is checked again with the lifetime check off.
        /// </summary>
        internal static async Task<string> MessageAsync(JwtBearerChallengeContext context)
        {
            if (context.AuthenticateFailure is not SecurityTokenExpiredException)
            {
                return NotAuthorized;
            }

            var token = ReadToken(context.Request);
            if (token is null)
            {
                return NotAuthorized;
            }

            var services = context.HttpContext.RequestServices;
            var parameters = TokenValidation.Create(
                services.GetRequiredService<ISigningKeyProvider>().Key,
                services.GetRequiredService<IOptions<IdentityConfiguration>>().Value,
                validateLifetime: false);
            var result = await new JsonWebTokenHandler().ValidateTokenAsync(token, parameters);

            return result.IsValid ? Expired : NotAuthorized;
        }

        /// <summary>
        /// The token the bearer handler read: the SignalR hub's <c>access_token</c> query value (see
        /// <c>OnMessageReceived</c>), otherwise the <c>Authorization: Bearer</c> header.
        /// </summary>
        private static string? ReadToken(HttpRequest request)
        {
            var query = request.Query["access_token"].ToString();
            if (!string.IsNullOrEmpty(query) && request.Path.StartsWithSegments(ApplicationConstants.SignalR.HubUrl))
            {
                return query;
            }

            var header = request.Headers.Authorization.ToString();
            const string scheme = "Bearer ";
            return header.StartsWith(scheme, StringComparison.OrdinalIgnoreCase) ? header[scheme.Length..].Trim() : null;
        }
    }
}
