using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Harmony.Shared.Constants.Permission;
using Microsoft.IdentityModel.Tokens;

namespace Harmony.Api.IntegrationTests.Harness
{
    /// <summary>
    /// Issues tokens the way <c>IdentityService</c> does (FR-007): the same claim types, the permission claims of the
    /// user's roles (FR-140), HMAC SHA-256, a key that is the UTF-8 bytes of the signing key, and the default issuer
    /// and audience (spec #44, FR-305). <see cref="For"/> signs with the run's key.
    /// </summary>
    public sealed class TestTokens(string signingKey)
    {
        /// <summary>The default <c>IdentityConfiguration:Issuer</c>.</summary>
        public const string Issuer = "harmony-api";

        /// <summary>The default <c>IdentityConfiguration:Audience</c>.</summary>
        public const string Audience = "harmony";

        /// <param name="expires">When the token expires (UTC); two hours from now by default. The Api allows no clock skew.</param>
        public string For(TestUser user, DateTime? expires = null) => ForKey(user, signingKey, expires);

        /// <summary>A token for <paramref name="user"/> signed with <paramref name="key"/>, for the negative checks.</summary>
        public static string ForKey(
            TestUser user,
            string key,
            DateTime? expires = null,
            string issuer = Issuer,
            string audience = Audience)
        {
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, user.Id),
                new(ClaimTypes.Email, user.Email),
                new(ClaimTypes.Name, user.FirstName),
                new(ClaimTypes.Surname, user.LastName),
                new(ClaimTypes.MobilePhone, string.Empty),
            };
            claims.AddRange(user.Roles.Select(role => new Claim(ClaimTypes.Role, role)));
            claims.AddRange(user.Permissions.Select(permission => new Claim(ApplicationClaimTypes.Permission, permission)));

            var credentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)), SecurityAlgorithms.HmacSha256);
            var token = new JwtSecurityToken(
                issuer: issuer,
                audience: audience,
                claims: claims,
                expires: expires ?? DateTime.UtcNow.AddHours(2),
                signingCredentials: credentials);
            return new JwtSecurityTokenHandler().WriteToken(token);
        }

        /// <summary>The payload of <paramref name="token"/> under an <c>alg: none</c> header and no signature (FR-306 d).</summary>
        public static string Unsigned(string token)
        {
            var header = Base64UrlEncoder.Encode("""{"alg":"none","typ":"JWT"}""");
            return $"{header}.{token.Split('.')[1]}.";
        }
    }
}
