using Harmony.Domain.Enums;

namespace Harmony.Application.Authorization
{
    /// <summary>
    /// Works out a user's access level on a board from its stored facts.
    /// </summary>
    public static class AccessLevels
    {
        /// <summary>
        /// Decides in this order: a board member has their board role; on a Workspace or Public board, a workspace
        /// member (the creator always counts as one) is a Member; on a Public board, anyone else is a public reader;
        /// otherwise there is no access.
        /// </summary>
        public static AccessLevel Decide(BoardAccessFacts facts)
        {
            ArgumentNullException.ThrowIfNull(facts);

            if (facts.Role is { } role)
            {
                return role switch
                {
                    UserBoardAccess.Admin => AccessLevel.Admin,
                    UserBoardAccess.Member => AccessLevel.Member,
                    UserBoardAccess.Observer => AccessLevel.Observer,
                    _ => throw new ArgumentOutOfRangeException(nameof(facts), role, "Unknown board role.")
                };
            }

            var isWorkspaceMember = facts.IsWorkspaceMember || facts.IsWorkspaceCreator;

            return facts.Visibility switch
            {
                BoardVisibility.Workspace or BoardVisibility.Public when isWorkspaceMember => AccessLevel.Member,
                BoardVisibility.Public => AccessLevel.PublicReader,
                _ => AccessLevel.None
            };
        }
    }
}
