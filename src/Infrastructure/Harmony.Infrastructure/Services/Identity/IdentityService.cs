using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using Harmony.Persistence.Identity;
using Harmony.Application.Configurations;
using Harmony.Shared.Constants.Identity;
using Harmony.Shared.Constants.User;
using Harmony.Shared.Wrapper;
using Harmony.Application.Contracts.Services.Identity;
using Harmony.Application.Requests.Identity;
using Harmony.Application.Responses;

namespace Harmony.Infrastructure.Services.Identity
{
    public class IdentityService : ITokenService
    {
        private const string InvalidClientToken = IdentityMessages.InvalidClientToken;

        private static string? _unknownAccountHash;

        private readonly UserManager<HarmonyUser> _userManager;
        private readonly RoleManager<HarmonyRole> _roleManager;
        private readonly IdentityConfiguration _identityConfig;
        private readonly ISigningKeyProvider _signingKey;
        private readonly IUserSessionService _sessions;
        private readonly SignInLockout _lockout;
        private readonly IHostEnvironment _environment;
        private readonly TimeProvider _time;
        private readonly ILogger<IdentityService> _logger;

        public IdentityService(
            UserManager<HarmonyUser> userManager, RoleManager<HarmonyRole> roleManager,
            IOptions<IdentityConfiguration> identityConfig, ISigningKeyProvider signingKey,
            IUserSessionService sessions, SignInLockout lockout, IHostEnvironment environment, TimeProvider time,
            ILogger<IdentityService> logger)
        {
            _logger = logger;
            _userManager = userManager;
            _roleManager = roleManager;
            _identityConfig = identityConfig.Value;
            _signingKey = signingKey;
            _sessions = sessions;
            _lockout = lockout;
            _environment = environment;
            _time = time;
        }

        /// <summary>
        /// Signs in (spec #44): account lookup, lock, password, then status, so the answer reveals nothing about an
        /// account until its correct password is given (FR-333 to FR-336, FR-356). Every generic failure performs
        /// exactly one password-hash verification (NFR-304).
        /// </summary>
        public async Task<Result<TokenResponse>> LoginAsync(TokenRequest model)
        {
            var login = model.Email ?? string.Empty;
            var password = model.Password ?? string.Empty;
            var user = await _userManager.FindByEmailAsync(login) ?? await _userManager.FindByNameAsync(login);

            if (user is null)
            {
                VerifyAgainstUnknownAccount(password);
                // Not the submitted email: it may be a mistyped password or someone else's address (NFR-303).
                _logger.LogInformation("Sign-in failed: unknown account.");
                return await Result<TokenResponse>.FailAsync(IdentityMessages.GenericSignInFailure);
            }

            if (_lockout.IsLocked(user))
            {
                // No count and no longer lock (FR-334); the verification only keeps the timing alike.
                await _userManager.CheckPasswordAsync(user, password);
                _logger.LogInformation("Sign-in failed for {UserId}: the account is locked.", user.Id);
                return await Result<TokenResponse>.FailAsync(IdentityMessages.GenericSignInFailure);
            }

            var passwordValid = await _userManager.CheckPasswordAsync(user, password);
            var published = !_environment.IsDevelopment()
                && string.Equals(password, UserConstants.DefaultPassword, StringComparison.Ordinal);

            if (!passwordValid || published)
            {
                // Outside Development the published password counts as a wrong one (FR-316).
                if (published)
                {
                    _logger.LogWarning("Sign-in refused for {UserId}: the published password is not accepted outside Development.", user.Id);
                }
                else
                {
                    _logger.LogInformation("Sign-in failed for {UserId}: wrong password.", user.Id);
                }

                if (await _lockout.RecordFailureAsync(user))
                {
                    _logger.LogWarning("Account {UserId} locked for {LockoutMinutes} minutes after {LockoutAttempts} failed sign-ins.",
                        user.Id, _identityConfig.LockoutMinutes, _identityConfig.LockoutAttempts);
                }

                return await Result<TokenResponse>.FailAsync(IdentityMessages.GenericSignInFailure);
            }

            await _lockout.ResetAsync(user);

            if (!user.IsActive)
            {
                return await Result<TokenResponse>.FailAsync(IdentityMessages.UserNotActive);
            }

            if (!user.EmailConfirmed)
            {
                return await Result<TokenResponse>.FailAsync(IdentityMessages.EmailNotConfirmed);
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
            if (userId is null)
            {
                return await Result<TokenResponse>.FailAsync(InvalidClientToken);
            }

            var sessionId = await _sessions.FindLiveAsync(userId, model.RefreshToken);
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

        /// <summary>
        /// One verification against a hash of a random value, made once per process, so an unknown account costs what a
        /// wrong password costs (NFR-304). The result is ignored.
        /// </summary>
        private void VerifyAgainstUnknownAccount(string password)
        {
            var hasher = _userManager.PasswordHasher;
            var unknown = new HarmonyUser();
            var hash = LazyInitializer.EnsureInitialized(ref _unknownAccountHash,
                () => hasher.HashPassword(unknown, Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))));
            hasher.VerifyHashedPassword(unknown, hash, password);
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