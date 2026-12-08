using Harmony.Application.Authorization;
using Harmony.Application.Notifications.Email;
using Harmony.Domain.Enums;
using Harmony.Infrastructure.IntegrationTests.Harness;
using Shouldly;
using Xunit;

namespace Harmony.Infrastructure.IntegrationTests.MemberChanges
{
    /// <summary>
    /// US2 of spec #35: the workspace creator C removes a member from the workspace while a board's Admins change the
    /// board, or while C removes another member. The first change is stored and the second is refused with its own
    /// rule's message, so every board keeps an Admin (FR-504 to FR-506, NFR-504).
    /// </summary>
    public class WorkspaceRemovalRaceTests(RelationalDatabaseFixture databases) : IClassFixture<RelationalDatabaseFixture>
    {
        private const string OneBoardWithoutAdmin = "Removing this member would leave 1 board without an Admin.";

        // Flagged concern 2 of spec #35: X's request runs after X has left the workspace, because the authorization step
        // let X in before the request waited. A fix for that concern changes this expectation on purpose.
        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-504")]
        [Trait("Requirement", "FR-506")]
        [Trait("Requirement", "NFR-501")]
        [Trait("Requirement", "NFR-502")]
        [Trait("Requirement", "NFR-504")]
        public async Task WorkspaceRemovalThenDemote_DemoteIsRefused(RelationalProvider provider)
        {
            var workspace = await MemberChangeWorkspace.CreateAsync(await databases.GetAsync(provider));
            var x = await workspace.AdminAsync();
            var a = await workspace.AdminAsync();

            var outcome = await MemberChangeRace.RunAsync(workspace.Database,
                workspace.Creator, request => request.RemoveFromWorkspaceAsync(workspace.Workspace.Id, x.Id),
                x, request => request.ChangeRoleAsync(workspace.Board.Id, a.Id, UserBoardAccess.Member));

            outcome.First.Succeeded.ShouldBeTrue();
            outcome.Second.ShouldBeConflict(AccessMessages.LastBoardAdmin);
            (await workspace.AdminsAsync()).ShouldBe([a.Id], "A is the board's only Admin");
            (await workspace.RoleAsync(x)).ShouldBeNull();
            (await workspace.IsWorkspaceMemberAsync(x)).ShouldBeFalse();
            outcome.FirstRequest.Publisher.Published.Select(call => call.Message).ShouldHaveSingleItem().ShouldBeOfType<MemberRemovedFromWorkspaceNotification>();
            outcome.SecondRequest.Publisher.Published.ShouldBeEmpty();
            outcome.ShouldCallCacheAndPublisherOnlyOutsideTransactions();
        }

        // Flagged concern 2 of spec #35: X's request runs after X has left the workspace, because the authorization step
        // let X in before the request waited. A fix for that concern changes this expectation on purpose.
        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-504")]
        [Trait("Requirement", "FR-506")]
        [Trait("Requirement", "NFR-501")]
        [Trait("Requirement", "NFR-502")]
        [Trait("Requirement", "NFR-504")]
        public async Task WorkspaceRemovalThenBoardRemoval_BoardRemovalIsRefused(RelationalProvider provider)
        {
            var workspace = await MemberChangeWorkspace.CreateAsync(await databases.GetAsync(provider));
            var x = await workspace.AdminAsync();
            var a = await workspace.AdminAsync();

            var outcome = await MemberChangeRace.RunAsync(workspace.Database,
                workspace.Creator, request => request.RemoveFromWorkspaceAsync(workspace.Workspace.Id, x.Id),
                x, request => request.RemoveFromBoardAsync(workspace.Board.Id, a.Id));

            outcome.First.Succeeded.ShouldBeTrue();
            outcome.Second.ShouldBeConflict(AccessMessages.LastBoardAdmin);
            (await workspace.AdminsAsync()).ShouldBe([a.Id], "A is the board's only Admin");
            (await workspace.RoleAsync(x)).ShouldBeNull();
            (await workspace.IsWorkspaceMemberAsync(x)).ShouldBeFalse();
            outcome.FirstRequest.Publisher.Published.Select(call => call.Message).ShouldHaveSingleItem().ShouldBeOfType<MemberRemovedFromWorkspaceNotification>();
            outcome.SecondRequest.Publisher.Published.ShouldBeEmpty();
            outcome.ShouldCallCacheAndPublisherOnlyOutsideTransactions();
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-504")]
        [Trait("Requirement", "FR-506")]
        [Trait("Requirement", "NFR-501")]
        [Trait("Requirement", "NFR-502")]
        [Trait("Requirement", "NFR-504")]
        public async Task DemoteThenWorkspaceRemoval_WorkspaceRemovalIsRefused(RelationalProvider provider)
        {
            var workspace = await MemberChangeWorkspace.CreateAsync(await databases.GetAsync(provider));
            var x = await workspace.AdminAsync();
            var a = await workspace.AdminAsync();

            var outcome = await MemberChangeRace.RunAsync(workspace.Database,
                x, request => request.ChangeRoleAsync(workspace.Board.Id, a.Id, UserBoardAccess.Member),
                workspace.Creator, request => request.RemoveFromWorkspaceAsync(workspace.Workspace.Id, x.Id));

            outcome.First.Succeeded.ShouldBeTrue();
            outcome.Second.ShouldBeConflict(OneBoardWithoutAdmin);
            (await workspace.AdminsAsync()).ShouldBe([x.Id], "X is the board's only Admin");
            (await workspace.RoleAsync(a)).ShouldBe(UserBoardAccess.Member);
            (await workspace.IsWorkspaceMemberAsync(x)).ShouldBeTrue();
            outcome.FirstRequest.Publisher.Published.ShouldBeEmpty("a role change sends no email");
            outcome.SecondRequest.Publisher.Published.ShouldBeEmpty();
            outcome.ShouldCallCacheAndPublisherOnlyOutsideTransactions();
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-504")]
        [Trait("Requirement", "FR-506")]
        [Trait("Requirement", "NFR-501")]
        [Trait("Requirement", "NFR-502")]
        [Trait("Requirement", "NFR-504")]
        public async Task BoardRemovalThenWorkspaceRemoval_WorkspaceRemovalIsRefused(RelationalProvider provider)
        {
            var workspace = await MemberChangeWorkspace.CreateAsync(await databases.GetAsync(provider));
            var x = await workspace.AdminAsync();
            var a = await workspace.AdminAsync();

            var outcome = await MemberChangeRace.RunAsync(workspace.Database,
                x, request => request.RemoveFromBoardAsync(workspace.Board.Id, a.Id),
                workspace.Creator, request => request.RemoveFromWorkspaceAsync(workspace.Workspace.Id, x.Id));

            outcome.First.Succeeded.ShouldBeTrue();
            outcome.Second.ShouldBeConflict(OneBoardWithoutAdmin);
            (await workspace.AdminsAsync()).ShouldBe([x.Id], "X is the board's only Admin");
            (await workspace.RoleAsync(a)).ShouldBeNull();
            (await workspace.IsWorkspaceMemberAsync(x)).ShouldBeTrue();
            outcome.FirstRequest.Publisher.Published.Select(call => call.Message).ShouldHaveSingleItem().ShouldBeOfType<MemberRemovedFromBoardNotification>();
            outcome.SecondRequest.Publisher.Published.ShouldBeEmpty();
            outcome.ShouldCallCacheAndPublisherOnlyOutsideTransactions();
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-505")]
        [Trait("Requirement", "FR-506")]
        [Trait("Requirement", "NFR-501")]
        [Trait("Requirement", "NFR-502")]
        public async Task TwoWorkspaceRemovals_OneBoard_SecondIsRefused(RelationalProvider provider)
        {
            var workspace = await MemberChangeWorkspace.CreateAsync(await databases.GetAsync(provider));
            var x = await workspace.AdminAsync();
            var a = await workspace.AdminAsync();

            var outcome = await MemberChangeRace.RunAsync(workspace.Database,
                workspace.Creator, request => request.RemoveFromWorkspaceAsync(workspace.Workspace.Id, x.Id),
                workspace.Creator, request => request.RemoveFromWorkspaceAsync(workspace.Workspace.Id, a.Id));

            outcome.First.Succeeded.ShouldBeTrue();
            outcome.Second.ShouldBeConflict(OneBoardWithoutAdmin);
            (await workspace.AdminsAsync()).ShouldBe([a.Id], "the board keeps exactly one Admin");
            (await workspace.IsWorkspaceMemberAsync(x)).ShouldBeFalse();
            (await workspace.IsWorkspaceMemberAsync(a)).ShouldBeTrue();
            outcome.FirstRequest.Publisher.Published.Select(call => call.Message).ShouldHaveSingleItem().ShouldBeOfType<MemberRemovedFromWorkspaceNotification>();
            outcome.SecondRequest.Publisher.Published.ShouldBeEmpty();
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-505")]
        [Trait("Requirement", "FR-506")]
        [Trait("Requirement", "NFR-501")]
        [Trait("Requirement", "NFR-502")]
        public async Task TwoWorkspaceRemovals_TwoBoards_SecondCountsTwoBoards(RelationalProvider provider)
        {
            var workspace = await MemberChangeWorkspace.CreateAsync(await databases.GetAsync(provider));
            var second = await workspace.BoardAsync();
            var x = await workspace.AdminAsync(workspace.Board, second);
            var a = await workspace.AdminAsync(workspace.Board, second);

            var outcome = await MemberChangeRace.RunAsync(workspace.Database,
                workspace.Creator, request => request.RemoveFromWorkspaceAsync(workspace.Workspace.Id, x.Id),
                workspace.Creator, request => request.RemoveFromWorkspaceAsync(workspace.Workspace.Id, a.Id));

            outcome.First.Succeeded.ShouldBeTrue();
            outcome.Second.ShouldBeConflict("Removing this member would leave 2 boards without an Admin.");
            (await workspace.AdminsAsync()).ShouldBe([a.Id], "the first board keeps exactly one Admin");
            (await workspace.AdminsAsync(second)).ShouldBe([a.Id], "the second board keeps exactly one Admin");
            (await workspace.IsWorkspaceMemberAsync(a)).ShouldBeTrue();
            outcome.FirstRequest.Publisher.Published.Select(call => call.Message).ShouldHaveSingleItem().ShouldBeOfType<MemberRemovedFromWorkspaceNotification>();
            outcome.SecondRequest.Publisher.Published.ShouldBeEmpty();
        }
    }
}
