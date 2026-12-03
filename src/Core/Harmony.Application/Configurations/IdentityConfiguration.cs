namespace Harmony.Application.Configurations
{
    /// <summary>
    /// Tokens, sessions, lockout and the sign-in rate limit of the Api (spec #44, configuration contract;
    /// ADR 2026-12-03 identity tokens and sessions). The Api stops at startup when a value is outside its range.
    /// </summary>
    public class IdentityConfiguration
    {
        public const string SectionName = "IdentityConfiguration";

        /// <summary>
        /// The HS256 signing key: at least 32 bytes in UTF-8, required outside Development. Secret: set it in user
        /// secrets, <c>.env</c> or <c>harmony-secrets</c>, never in a committed file.
        /// </summary>
        public string SigningKey { get; set; }

        public string Issuer { get; set; } = "harmony-api";

        public string Audience { get; set; } = "harmony";

        public int AccessTokenMinutes { get; set; } = 15;

        public int SessionIdleDays { get; set; } = 7;

        public int SessionAbsoluteDays { get; set; } = 30;

        public int MaxSessionsPerUser { get; set; } = 10;

        public int LockoutAttempts { get; set; } = 5;

        public int LockoutMinutes { get; set; } = 15;

        public int SignInRequestsPerMinute { get; set; } = 10;

        /// <summary>
        /// IP addresses or CIDR networks whose <c>X-Forwarded-For</c> the Api believes. No initializer: the
        /// configuration binder appends to an initialized array, so the loopback default is applied after binding.
        /// </summary>
        public string[] TrustedProxies { get; set; }
    }
}
