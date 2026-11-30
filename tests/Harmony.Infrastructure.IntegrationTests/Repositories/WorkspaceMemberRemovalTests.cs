using Harmony.Domain.Enums;
using Harmony.Infrastructure.IntegrationTests.Harness;
using Harmony.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace Harmony.Infrastructure.IntegrationTests.Repositories
{
    /// <summary>
    /// The stored data behind the board and workspace membership rules (spec #27): the last Admin of a board (FR-225),
    /// the boards a member is the only Admin of (FR-234), and removing a workspace member together with their board
    /// memberships in that workspace (FR-233).
    /// </summary>
    public class WorkspaceMemberRemovalTests(RelationalDatabaseFixture databases) : IClassFixture<RelationalDatabaseFixture>
    {
        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-233")]
        public async Task RemoveMemberWithBoardMemberships_RemovesOnlyThatWorkspacesBoards(RelationalProvider provider)
        {
            var start = await TestBoard.CreateAsync(await databases.GetAsync(provider));
            var data = start.Data;
            var member = await data.UserAsync();
            await data.WorkspaceMemberAsync(start.Workspace, member);
            var privateBoard = await data.BoardAsync(start.Workspace, start.User, BoardVisibility.Private);
            await data.BoardMemberAsync(start.Board, member, UserBoardAccess.Observer);
            await data.BoardMemberAsync(privateBoard, member, UserBoardAccess.Member);
            var otherWorkspace = await data.WorkspaceAsync(start.User);
            await data.WorkspaceMemberAsync(otherWorkspace, member);
            var otherBoard = await data.BoardAsync(otherWorkspace, start.User);
            await data.BoardMemberAsync(otherBoard, member, UserBoardAccess.Member);
            var bystander = await data.UserAsync();
            await data.WorkspaceMemberAsync(start.Workspace, bystander);
            await data.BoardMemberAsync(start.Board, bystander, UserBoardAccess.Member);
            var ct = TestContext.Current.CancellationToken;

            await using (var services = new ServiceFactory(start.Database))
            {
                var boards = await new UserWorkspaceRepository(services.Context).RemoveMemberWithBoardMembershipsAsync(start.Workspace.Id, member.Id);

                boards.ShouldNotBeNull().ShouldBe([start.Board.Id, privateBoard.Id], ignoreOrder: true);
            }

            await using var check = new ServiceFactory(start.Database);
            (await check.Context.UserWorkspaces.AnyAsync(row => row.WorkspaceId == start.Workspace.Id && row.UserId == member.Id, ct)).ShouldBeFalse();
            (await check.Context.UserBoards.Where(row => row.UserId == member.Id).Select(row => row.BoardId).ToListAsync(ct))
                .ShouldBe([otherBoard.Id], "only the other workspace's board membership stays");
            (await check.Context.UserWorkspaces.AnyAsync(row => row.WorkspaceId == otherWorkspace.Id && row.UserId == member.Id, ct)).ShouldBeTrue();
            (await check.Context.UserBoards.AnyAsync(row => row.BoardId == start.Board.Id && row.UserId == bystander.Id, ct)).ShouldBeTrue();
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-233")]
        public async Task RemoveMemberWithBoardMemberships_NotAMember_ReturnsNullAndKeepsBoardMemberships(RelationalProvider provider)
        {
            var start = await TestBoard.CreateAsync(await databases.GetAsync(provider));
            var outsider = await start.Data.UserAsync();
            await start.Data.BoardMemberAsync(start.Board, outsider, UserBoardAccess.Member);
            var ct = TestContext.Current.CancellationToken;

            await using (var services = new ServiceFactory(start.Database))
            {
                (await new UserWorkspaceRepository(services.Context).RemoveMemberWithBoardMembershipsAsync(start.Workspace.Id, outsider.Id)).ShouldBeNull();
            }

            await using var check = new ServiceFactory(start.Database);
            (await check.Context.UserBoards.AnyAsync(row => row.BoardId == start.Board.Id && row.UserId == outsider.Id, ct)).ShouldBeTrue();
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-234")]
        public async Task CountBoardsWithOnlyAdmin_OnlyAdminOfOneOfTwoAdminBoards_ReturnsOne(RelationalProvider provider)
        {
            var start = await TestBoard.CreateAsync(await databases.GetAsync(provider));
            var data = start.Data;
            var member = await data.UserAsync();
            var other = await data.UserAsync();
            await data.WorkspaceMemberAsync(start.Workspace, member);
            var shared = await data.BoardAsync(start.Workspace, start.User, BoardVisibility.Private);
            var observed = await data.BoardAsync(start.Workspace, start.User, BoardVisibility.Private);
            var otherWorkspace = await data.WorkspaceAsync(start.User);
            var elsewhere = await data.BoardAsync(otherWorkspace, start.User);
            await data.BoardMemberAsync(start.Board, member, UserBoardAccess.Admin);
            await data.BoardMemberAsync(shared, member, UserBoardAccess.Admin);
            await data.BoardMemberAsync(shared, other, UserBoardAccess.Admin);
            await data.BoardMemberAsync(observed, member, UserBoardAccess.Observer);
            await data.BoardMemberAsync(elsewhere, member, UserBoardAccess.Admin);

            await using var services = new ServiceFactory(start.Database);
            var repository = new UserWorkspaceRepository(services.Context);

            (await repository.CountBoardsWithOnlyAdminAsync(start.Workspace.Id, member.Id))
                .ShouldBe(1, "the start board only: the shared board has a second Admin, and the other workspace's board does not count");
            (await repository.CountBoardsWithOnlyAdminAsync(start.Workspace.Id, other.Id)).ShouldBe(0);
        }

        /// <summary>
        /// A retrospective board has no members of its own (#30): an Admin row there, as the defect wrote them, leaves no
        /// board without an Admin, so it must not block removing the member from the workspace (FR-234).
        /// </summary>
        [Theory]
        [BothProviders]
        [Trait("Bug", "30")]
        public async Task CountBoardsWithOnlyAdmin_AdminRowOnRetrospectiveBoard_IsNotCounted(RelationalProvider provider)
        {
            var start = await TestBoard.CreateAsync(await databases.GetAsync(provider));
            var data = start.Data;
            var member = await data.UserAsync();
            await data.WorkspaceMemberAsync(start.Workspace, member);
            var retrospective = await data.RetrospectiveBoardAsync(start.Board, start.User);
            await data.BoardMemberAsync(retrospective, member, UserBoardAccess.Admin);

            await using var services = new ServiceFactory(start.Database);
            var repository = new UserWorkspaceRepository(services.Context);

            (await repository.CountBoardsWithOnlyAdminAsync(start.Workspace.Id, member.Id)).ShouldBe(0);
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-225")]
        public async Task CountAdmins_MixedRoles_CountsOnlyAdminsOfThatBoard(RelationalProvider provider)
        {
            var start = await TestBoard.CreateAsync(await databases.GetAsync(provider));
            var data = start.Data;
            await data.BoardMemberAsync(start.Board, start.User, UserBoardAccess.Admin);
            await data.BoardMemberAsync(start.Board, await data.UserAsync(), UserBoardAccess.Admin);
            await data.BoardMemberAsync(start.Board, await data.UserAsync(), UserBoardAccess.Member);
            await data.BoardMemberAsync(start.Board, await data.UserAsync(), UserBoardAccess.Observer);
            var otherBoard = await data.BoardAsync(start.Workspace, start.User);
            await data.BoardMemberAsync(otherBoard, await data.UserAsync(), UserBoardAccess.Admin);

            await using var services = new ServiceFactory(start.Database);
            var repository = new UserBoardRepository(services.Context);

            (await repository.CountAdminsAsync(start.Board.Id)).ShouldBe(2);
            (await repository.CountAdminsAsync(Guid.NewGuid())).ShouldBe(0);
        }
    }
}
