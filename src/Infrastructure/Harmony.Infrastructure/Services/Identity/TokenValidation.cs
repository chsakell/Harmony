using System.Security.Claims;
using Harmony.Application.Configurations;
using Microsoft.IdentityModel.Tokens;

namespace Harmony.Infrastructure.Services.Identity
{
    /// <summary>
    /// The one definition of a valid access token, shared by the bearer check and the renewal check so they cannot
    /// drift apart (spec #44, FR-305, FR-306; NFR-301, RFC 8725): HS256 only, signed with the Api's key, the
    /// configured issuer and audience, an expiry, and no clock skew.
    /// </summary>
    public static class TokenValidation
    {
        /// <param name="validateLifetime">False only for renewal, which accepts an expired access token (FR-323).</param>
        public static TokenValidationParameters Create(byte[] key, IdentityConfiguration configuration, bool validateLifetime) => new()
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(key),
            RequireSignedTokens = true,
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ValidateIssuer = true,
            ValidIssuer = configuration.Issuer,
            ValidateAudience = true,
            ValidAudience = configuration.Audience,
            RequireExpirationTime = true,
            ValidateLifetime = validateLifetime,
            RoleClaimType = ClaimTypes.Role,
            ClockSkew = TimeSpan.Zero,
        };
    }
}
