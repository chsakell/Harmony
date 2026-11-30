namespace Harmony.Application.Authorization
{
    /// <summary>
    /// Decides whether a user may send a declared request: it resolves the declared IDs to their owning board or
    /// workspace and compares the user's access with the request's required access.
    /// </summary>
    public interface IResourceAuthorizer
    {
        /// <summary>
        /// Allowed, hidden or forbidden. When allowed, the owning board is written where the request declared it.
        /// </summary>
        Task<AccessDecision> AuthorizeAsync(IResourceRequest request, string userId);
    }
}
