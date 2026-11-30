using Harmony.Application.Authorization;

namespace Harmony.Application.Contracts.Services.Authorization
{
    /// <summary>
    /// Reads what the authorization step needs from the stored data: the owning board of a board item, and the facts
    /// that decide a user's access to a board or a workspace. Inactive workspaces and child cards are included.
    /// </summary>
    public interface IResourceAccessService
    {
        /// <summary>
        /// The board that a board item of <paramref name="kind"/> belongs to, or null when the ID names nothing.
        /// For <see cref="ResourceKind.Board"/>, the board itself.
        /// </summary>
        Task<Guid?> GetOwningBoardAsync(ResourceKind kind, Guid id);

        /// <summary>
        /// The owning board of each ID that names a board item of <paramref name="kind"/>, in one query. IDs that
        /// name nothing are left out.
        /// </summary>
        Task<IReadOnlyDictionary<Guid, Guid>> GetOwningBoardsAsync(ResourceKind kind, IReadOnlyCollection<Guid> ids);

        /// <summary>
        /// The facts that decide <paramref name="userId"/>'s access level on the board, or null when there is no
        /// such board.
        /// </summary>
        Task<BoardAccessFacts> GetBoardAccessAsync(Guid boardId, string userId);

        /// <summary>
        /// Whether <paramref name="userId"/> created or is a member of the workspace, or null when there is no such
        /// workspace.
        /// </summary>
        Task<WorkspaceAccessFacts> GetWorkspaceAccessAsync(Guid workspaceId, string userId);
    }
}
