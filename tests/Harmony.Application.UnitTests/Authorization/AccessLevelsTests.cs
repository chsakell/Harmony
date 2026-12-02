using Harmony.Application.Authorization;
using Harmony.Domain.Enums;
using Shouldly;
using Xunit;

namespace Harmony.Application.UnitTests.Authorization
{
    /// <summary>
    /// The access-level order from the spec's Definitions: a board role first, then workspace membership on a
    /// Workspace or Public board, then a public reader on a Public board, else no access.
    /// </summary>
    public class AccessLevelsTests
    {
        private static readonly Guid BoardId = Guid.NewGuid();
        private static readonly Guid WorkspaceId = Guid.NewGuid();

        private static BoardAccessFacts Facts(BoardVisibility visibility, UserBoardAccess? role = null,
            bool isWorkspaceMember = false, bool isWorkspaceCreator = false) =>
            new(BoardId, WorkspaceId, visibility, role, isWorkspaceMember, isWorkspaceCreator, ParentBoardId: null);

        [Theory]
        [Trait("Requirement", "FR-205")]
        [InlineData(BoardVisibility.Private, UserBoardAccess.Admin, AccessLevel.Admin)]
        [InlineData(BoardVisibility.Private, UserBoardAccess.Member, AccessLevel.Member)]
        [InlineData(BoardVisibility.Private, UserBoardAccess.Observer, AccessLevel.Observer)]
        [InlineData(BoardVisibility.Workspace, UserBoardAccess.Admin, AccessLevel.Admin)]
        [InlineData(BoardVisibility.Public, UserBoardAccess.Observer, AccessLevel.Observer)]
        public void Decide_BoardMember_HasTheirBoardRole(BoardVisibility visibility, UserBoardAccess role,
            AccessLevel expected)
        {
            AccessLevels.Decide(Facts(visibility, role)).ShouldBe(expected);
        }

        [Theory]
        [Trait("Requirement", "FR-205")]
        [InlineData(BoardVisibility.Workspace)]
        [InlineData(BoardVisibility.Public)]
        public void Decide_ObserverRoleAndWorkspaceMember_RoleWins(BoardVisibility visibility)
        {
            AccessLevels.Decide(Facts(visibility, UserBoardAccess.Observer, isWorkspaceMember: true))
                .ShouldBe(AccessLevel.Observer);
        }

        [Theory]
        [Trait("Requirement", "FR-205")]
        [InlineData(BoardVisibility.Workspace)]
        [InlineData(BoardVisibility.Public)]
        public void Decide_WorkspaceMemberWithoutRole_OnWorkspaceOrPublicBoard_IsMember(BoardVisibility visibility)
        {
            AccessLevels.Decide(Facts(visibility, isWorkspaceMember: true)).ShouldBe(AccessLevel.Member);
        }

        [Fact]
        [Trait("Requirement", "FR-205")]
        public void Decide_WorkspaceMemberWithoutRole_OnPrivateBoard_IsNone()
        {
            AccessLevels.Decide(Facts(BoardVisibility.Private, isWorkspaceMember: true)).ShouldBe(AccessLevel.None);
        }

        [Theory]
        [Trait("Requirement", "FR-205")]
        [InlineData(BoardVisibility.Workspace, AccessLevel.Member)]
        [InlineData(BoardVisibility.Public, AccessLevel.Member)]
        [InlineData(BoardVisibility.Private, AccessLevel.None)]
        public void Decide_CreatorWithoutMembershipRow_CountsAsWorkspaceMember(BoardVisibility visibility,
            AccessLevel expected)
        {
            AccessLevels.Decide(Facts(visibility, isWorkspaceCreator: true)).ShouldBe(expected);
        }

        [Fact]
        [Trait("Requirement", "FR-204")]
        public void Decide_Outsider_OnPublicBoard_IsPublicReader()
        {
            AccessLevels.Decide(Facts(BoardVisibility.Public)).ShouldBe(AccessLevel.PublicReader);
        }

        [Theory]
        [Trait("Requirement", "FR-204")]
        [InlineData(BoardVisibility.Private)]
        [InlineData(BoardVisibility.Workspace)]
        public void Decide_Outsider_ElsewhereThanPublic_IsNone(BoardVisibility visibility)
        {
            AccessLevels.Decide(Facts(visibility)).ShouldBe(AccessLevel.None);
        }
    }
}
