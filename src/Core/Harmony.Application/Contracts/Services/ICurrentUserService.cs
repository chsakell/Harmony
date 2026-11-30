namespace Harmony.Application.Contracts.Services
{
    /// <summary>
    /// Service to access logged in user
    /// </summary>
    public interface ICurrentUserService
    {
        string UserId { get; }
        string FullName { get; }
        bool IsTrustedClientRequest { get; }

        /// <summary>
        /// True when one of the gRPC services serves the request (an internal call, spec #27 FR-215). It is decided
        /// from the endpoint being served, never from a header.
        /// </summary>
        bool IsInternalCall { get; }
        string GetHeader(string name);
    }
}
