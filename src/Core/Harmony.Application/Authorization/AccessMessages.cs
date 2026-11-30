namespace Harmony.Application.Authorization
{
    /// <summary>
    /// The refusal messages of the authorization step (spec #27, NFR-205), and the marker type of their localizer: the
    /// step is generic, so it cannot use its own type.
    /// </summary>
    public sealed class AccessMessages
    {
        public const string NotFound = "The requested item was not found.";

        public const string Forbidden = "You are not authorized to access this resource.";

        /// <summary>FR-224, FR-226: the user to add is not a member of the board's workspace.</summary>
        public const string AskWorkspaceCreator = "Only the workspace creator can add new people to this workspace.";

        /// <summary>FR-226: a non-Admin adds a workspace member who has no access to the board.</summary>
        public const string AskBoardAdmin = "Only a board Admin can add new people to this board.";

        /// <summary>FR-225.</summary>
        public const string LastBoardAdmin = "A board must keep at least one Admin.";

        /// <summary>#30: a retrospective board's access comes from its parent board (FR-209), so it has no members of its own.</summary>
        public const string MembersOnParentBoard = "Members of a retrospective board are managed on its parent board.";

        /// <summary>FR-232.</summary>
        public const string WorkspaceCreatorStays = "The workspace creator cannot be removed from the workspace.";

        /// <summary>FR-234, for one board; the argument is the number of boards.</summary>
        public const string BoardWithoutAdmin = "Removing this member would leave {0} board without an Admin.";

        /// <summary>FR-234, for several boards; the argument is the number of boards.</summary>
        public const string BoardsWithoutAdmin = "Removing this member would leave {0} boards without an Admin.";

        private AccessMessages()
        {
        }
    }
}
