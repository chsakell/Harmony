using Harmony.Domain.Enums;

namespace Harmony.Application.Authorization
{
    /// <summary>
    /// The stored facts that decide a user's access level on one board.
    /// </summary>
    /// <param name="BoardId">The board.</param>
    /// <param name="WorkspaceId">The board's workspace.</param>
    /// <param name="Visibility">The board's visibility.</param>
    /// <param name="Role">The user's board role, or null when they are not a board member.</param>
    /// <param name="IsWorkspaceMember">Whether the user has a membership row for the board's workspace.</param>
    /// <param name="IsWorkspaceCreator">Whether the user created the board's workspace.</param>
    /// <param name="ParentBoardId">For a retrospective board, the board it was created from.</param>
    public record BoardAccessFacts(
        Guid BoardId,
        Guid WorkspaceId,
        BoardVisibility Visibility,
        UserBoardAccess? Role,
        bool IsWorkspaceMember,
        bool IsWorkspaceCreator,
        Guid? ParentBoardId);
}
