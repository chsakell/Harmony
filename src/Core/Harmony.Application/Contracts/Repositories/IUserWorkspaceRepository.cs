using Harmony.Application.Features.Workspaces.Queries.GetWorkspaceUsers;
using Harmony.Domain.Entities;

namespace Harmony.Application.Contracts.Repositories
{
    /// <summary>
    /// Repository to access User Workspaces
    /// </summary>
    public interface IUserWorkspaceRepository
    {
        IQueryable<UserWorkspace> Entities { get; }
        Task AddAsync(UserWorkspace userWorkspace);
        Task<int> CreateAsync(UserWorkspace userWorkspace);
        Task<int> CountWorkspaceUsers(Guid workspaceId);
        Task<List<string>> GetWorkspaceUsers(Guid workspaceId, int pageNumber, int pageSize);
        Task<List<string>> FindWorkspaceUsers(Guid workspaceId, List<string> userIds);
        Task<int> RemoveAsync(UserWorkspace userWorkspace);
        Task<UserWorkspace?> GetUserWorkspace(Guid workspaceId, string userId);
        Task<List<UserWorkspaceResponse>> SearchWorkspaceUsers(Guid workspaceId, string term, int pageNumber, int pageSize);
        Task<List<UserWorkspaceResponse>> SearchWorkspaceUsers(Guid workspaceId, string term);
        Task<int> CountWorkspaceUsers(Guid workspaceId, string term, int pageNumber, int pageSize);
        IQueryable<Board> GetUserWorkspaceBoardsQuery(Guid? workspaceId, string userId);

        /// <summary>The number of the workspace's boards on which the user is the only Admin (spec #27, FR-234).</summary>
        Task<int> CountBoardsWithOnlyAdminAsync(Guid workspaceId, string userId);

        /// <summary>
        /// Removes the user from the workspace and from every board of the workspace, in one save (spec #27, FR-233).
        /// Returns the boards the user was removed from, or null when the user is not a member of the workspace, in
        /// which case nothing is removed.
        /// </summary>
        Task<IReadOnlyList<Guid>> RemoveMemberWithBoardMembershipsAsync(Guid workspaceId, string userId);
    }
}
