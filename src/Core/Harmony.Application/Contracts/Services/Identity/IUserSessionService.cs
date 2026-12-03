namespace Harmony.Application.Contracts.Services.Identity
{
    /// <summary>A renewal token handed to the client, and when its session ends at the latest (UTC).</summary>
    public sealed record IssuedSession(string RenewalToken, DateTime ExpiresUtc);

    /// <summary>
    /// Per-device sessions (spec #44, US3; ADR 2026-12-03 identity tokens and sessions, point 3). Only the SHA-256 hash
    /// of a renewal token is stored (NFR-302).
    /// </summary>
    public interface IUserSessionService
    {
        /// <summary>
        /// Starts a session for <paramref name="userId"/> (FR-321) after deleting the user's expired sessions and, at
        /// <c>MaxSessionsPerUser</c>, ending the least recently used one (FR-322).
        /// </summary>
        Task<IssuedSession> StartAsync(string userId);

        /// <summary>
        /// The ID of <paramref name="userId"/>'s session whose current renewal token is <paramref name="renewalToken"/>,
        /// or null when there is none. A session past its idle or absolute expiry is ended and not returned
        /// (FR-324, FR-325).
        /// </summary>
        Task<Guid?> FindLiveAsync(string userId, string renewalToken);

        /// <summary>
        /// Replaces the session's renewal token and extends its idle expiry (FR-323, FR-355). Null when
        /// <paramref name="renewalToken"/> is no longer the session's current token, for example after a concurrent renewal.
        /// </summary>
        Task<IssuedSession> RotateAsync(Guid sessionId, string renewalToken);

        /// <summary>Ends a session (FR-326).</summary>
        Task EndAsync(Guid sessionId);

        /// <summary>Deletes every session past its idle or absolute expiry (FR-328); returns how many.</summary>
        Task<int> DeleteExpiredAsync();
    }
}
