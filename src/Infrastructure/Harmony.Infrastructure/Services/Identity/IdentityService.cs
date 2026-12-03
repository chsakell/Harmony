using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Harmony.Persistence.Identity;
using Harmony.Application.Configurations;
using Harmony.Shared.Wrapper;
using Harmony.Application.Contracts.Services.Identity;
using Harmony.Application.Requests.Identity;
using Harmony.Application.Responses;

namespace Harmony.Infrastructure.Services.Identity
{
    public class IdentityService : ITokenService
    {
        private const string InvalidErrorMessage = "Invalid email or password.";

        private readonly UserManager<HarmonyUser> _userManager;
        private readonly RoleManager<HarmonyRole> _roleManager;
        private readonly IdentityConfiguration _identityConfig;
        private const string InvalidClientToken = "Invalid Client Token.";

        private readonly ISigningKeyProvider _signingKey;
        private readonly IUserSessionService _sessions;
        private readonly TimeProvider _time;
        private readonly SignInManager<HarmonyUser> _signInManager;
        //private readonly IStringLocalizer<IdentityService> _localizer;

        public IdentityService(
            UserManager<HarmonyUser> userManager, RoleManager<HarmonyRole> roleManager,
            IOptions<IdentityConfiguration> identityConfig, ISigningKeyProvider signingKey,
            IUserSessionService sessions, TimeProvider time,
            SignInManager<HarmonyUser> signInManager)
        //IStringLocalizer<IdentityService> localizer)
        {
            _userManager = userManager;
            _roleManager = roleManager;
            _identityConfig = identityConfig.Value;
            _signingKey = signingKey;
            _sessions = sessions;
            _time = time;
            _signInManager = signInManager;
            //_localizer = localizer;
        }

        public async Task<Result<TokenResponse>> LoginAsync(TokenRequest model)
        {
            var user = await _userManager.FindByEmailAsync(model.Email);

            if (user == null)
            {
                user = await _userManager.FindByNameAsync(model.Email);

                if (user == null)
                {
                    return await Result<TokenResponse>.FailAsync("Invalid credentials.");
                }
            }

            if (!user.IsActive)
            {
                return await Result<TokenResponse>.FailAsync("User Not Active. Please contact the administrator.");
            }

            if (!user.EmailConfirmed)
            {
                return await Result<TokenResponse>.FailAsync("E-Mail not confirmed.");
            }

            var passwordValid = await _userManager.CheckPasswordAsync(user, model.Password);

            if (!passwordValid)
            {
                return await Result<TokenResponse>.FailAsync("Invalid Credentials.");
            }

            // A new session per sign-in; the user's other devices keep theirs (FR-321, FR-322).
            var session = await _sessions.StartAsync(user.Id);

            var token = await GenerateJwtAsync(user);
            var response = new TokenResponse
            {
                Token = token,
                RefreshToken = session.RenewalToken,
                UserImageURL = user.ProfilePicture
            };

            return await Result<TokenResponse>.SuccessAsync(response);
        }

        /// <summary>
        /// Renews a session (spec #44, FR-323 to FR-327, FR-355): the access token must be one this Api signed for the
        /// same user (its expiry ignored), the renewal token the session's current one, the session within its idle
        /// and absolute expiry, and the account active. Every refusal is the same 200 "Invalid Client Token.".
        /// </summary>
        public async Task<Result<TokenResponse>> GetRefreshTokenAsync(RefreshTokenRequest model)
        {
            if (string.IsNullOrEmpty(model?.Token) || string.IsNullOrEmpty(model.RefreshToken))
            {
                return await Result<TokenResponse>.FailAsync(InvalidClientToken);
            }

            ClaimsPrincipal principal;
            try
            {
                principal = GetPrincipalFromExpiredToken(model.Token);
            }
            catch (Exception exception) when (exception is SecurityTokenException or ArgumentException)
            {
                return await Result<TokenResponse>.FailAsync(InvalidClientToken);
            }

            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            var sessionId = userId is null ? null : await _sessions.FindLiveAsync(userId, model.RefreshToken);
            if (sessionId is null)
            {
                return await Result<TokenResponse>.FailAsync(InvalidClientToken);
            }

            var user = await _userManager.FindByIdAsync(userId);
            if (user is null || !user.IsActive)
            {
                await _sessions.EndAsync(sessionId.Value);
                return await Result<TokenResponse>.FailAsync(InvalidClientToken);
            }

            var renewed = await _sessions.RotateAsync(sessionId.Value, model.RefreshToken);
            if (renewed is null)
            {
                return await Result<TokenResponse>.FailAsync(InvalidClientToken);
            }

            var response = new TokenResponse
            {
                Token = await GenerateJwtAsync(user),
                RefreshToken = renewed.RenewalToken,
                RefreshTokenExpiryTime = renewed.ExpiresUtc,
            };
            return await Result<TokenResponse>.SuccessAsync(response);
        }

        /// <summary>An access token with the user's current roles and permissions (FR-323).</summary>
        private async Task<string> GenerateJwtAsync(HarmonyUser user)
        {
            var token = GenerateEncryptedToken(GetSigningCredentials(), await GetClaimsAsync(user));
            return token;
        }

        private async Task<IEnumerable<Claim>> GetClaimsAsync(HarmonyUser user)
        {
            var userClaims = await _userManager.GetClaimsAsync(user);
            var roles = await _userManager.GetRolesAsync(user);
            var roleClaims = new List<Claim>();
            var permissionClaims = new List<Claim>();
            foreach (var role in roles)
            {
                roleClaims.Add(new Claim(ClaimTypes.Role, role));
                var thisRole = await _roleManager.FindByNameAsync(role);
                var allPermissionsForThisRoles = await _roleManager.GetClaimsAsync(thisRole);
                permissionClaims.AddRange(allPermissionsForThisRoles);
            }

            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, user.Id),
                new(ClaimTypes.Email, user.Email),
                new(ClaimTypes.Name, user.FirstName),
                new(ClaimTypes.Surname, user.LastName),
                new(ClaimTypes.MobilePhone, user.PhoneNumber ?? string.Empty)
            }
            .Union(userClaims)
            .Union(roleClaims)
            .Union(permissionClaims);

            return claims;
        }

        /// <summary>An access token that expires <c>AccessTokenMinutes</c> after it is issued (FR-320).</summary>
        private string GenerateEncryptedToken(SigningCredentials signingCredentials, IEnumerable<Claim> claims)
        {
            var now = _time.GetUtcNow().UtcDateTime;
            var issuedAt = new Claim(JwtRegisteredClaimNames.Iat, EpochTime.GetIntDate(now).ToString(), ClaimValueTypes.Integer64);
            var token = new JwtSecurityToken(
               issuer: _identityConfig.Issuer,
               audience: _identityConfig.Audience,
               claims: claims.Append(issuedAt),
               notBefore: now,
               expires: now.AddMinutes(_identityConfig.AccessTokenMinutes),
               signingCredentials: signingCredentials);
            var tokenHandler = new JwtSecurityTokenHandler();
            var encryptedToken = tokenHandler.WriteToken(token);
            return encryptedToken;
        }

        /// <summary>The renewal check: the bearer check's rules, except that an expired token is accepted (FR-323).</summary>
        private ClaimsPrincipal GetPrincipalFromExpiredToken(string token)
        {
            var tokenValidationParameters = TokenValidation.Create(_signingKey.Key, _identityConfig, validateLifetime: false);
            var tokenHandler = new JwtSecurityTokenHandler();
            return tokenHandler.ValidateToken(token, tokenValidationParameters, out _);
        }

        private SigningCredentials GetSigningCredentials() =>
            new(new SymmetricSecurityKey(_signingKey.Key), SecurityAlgorithms.HmacSha256);
    }
}