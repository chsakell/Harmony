namespace Harmony.Persistence.Identity
{
    /// <summary>
    /// One signed-in device of a user (spec #44, Data model; ADR 2026-12-03 identity tokens and sessions, point 3).
    /// Only the SHA-256 hash of the session's current renewal token is stored (NFR-302). Times are UTC.
    /// </summary>
    public class UserSession
    {
        public Guid Id { get; set; }

        public string UserId { get; set; }

        /// <summary>Upper-case hex SHA-256 of the current renewal token: 64 characters.</summary>
        public string TokenHash { get; set; }

        public DateTime StartedUtc { get; set; }

        public DateTime LastUsedUtc { get; set; }

        /// <summary>When the session ends if it is not used: last use plus <c>SessionIdleDays</c>.</summary>
        public DateTime IdleExpiresUtc { get; set; }

        /// <summary>When the session ends however it is used: start plus <c>SessionAbsoluteDays</c>.</summary>
        public DateTime AbsoluteExpiresUtc { get; set; }
    }
}
