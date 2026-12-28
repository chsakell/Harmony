using Harmony.Application.Authorization;
using Harmony.Application.Notifications.Email;
using Harmony.Domain.Enums;
using Harmony.Infrastructure.IntegrationTests.Harness;
using Harmony.Persistence.Identity;
using Shouldly;
using Xunit;

namespace Harmony.Infrastructure.IntegrationTests.MemberChanges
{
    /// <summary>
    /// US1 of spec #35: two Admins of a board, A and B, each demote or remove the other at the same time. The first
    /// change is stored and the second is refused, so the board keeps an Admin (FR-501 to FR-503, FR-506, NFR-504).
    /// </summary>
    public class BoardAdminRaceTests(RelationalDatabaseFixture databases) : IClassFixture<RelationalDatabaseFixture>
    {
        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-501")]
        [Trait("Requirement", "NFR-502")]
        public async Task RoleChange_WhileFirstHoldsLock_WaitsOnWorkspaceRow(RelationalProvider provider)
        {
            var (workspace, a, b) = await TwoAdminsAsync(provider);

            var outcome = await MemberChangeRace.RunAsync(workspace.Database,
                a, request => request.ChangeRoleAsync(workspace.Board.Id, b.Id, UserBoardAccess.Member),
                b, request => request.ChangeRoleAsync(workspace.Board.Id, a.Id, UserBoardAccess.Member));

            outcome.SecondWaited.ShouldBeTrue("the second role change should wait on the workspace's row until the first is released");
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-502")]
        [Trait("Requirement", "NFR-502")]
        public async Task Demotion_AfterWaiting_CountsStoredAdminsAndIsRefused(RelationalProvider provider)
        {
            var (workspace, a, b) = await TwoAdminsAsync(provider);

            var outcome = await MemberChangeRace.RunAsync(workspace.Database,
                a, request => request.ChangeRoleAsync(workspace.Board.Id, b.Id, UserBoardAccess.Member),
                b, request => request.ChangeRoleAsync(workspace.Board.Id, a.Id, UserBoardAccess.Member));

            outcome.SecondWaited.ShouldBeTrue();
            outcome.First.Succeeded.ShouldBeTrue();
            outcome.Second.ShouldBeConflict(AccessMessages.LastBoardAdmin);
            (await workspace.AdminsAsync()).ShouldBe([a.Id]);
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-503")]
        [Trait("Requirement", "FR-506")]
        [Trait("Requirement", "NFR-501")]
        [Trait("Requirement", "NFR-502")]
        [Trait("Requirement", "NFR-504")]
        public async Task DemoteThenDemote_SecondIsRefused(RelationalProvider provider)
        {
            var (workspace, a, b) = await TwoAdminsAsync(provider);

            var outcome = await MemberChangeRace.RunAsync(workspace.Database,
                a, request => request.ChangeRoleAsync(workspace.Board.Id, b.Id, UserBoardAccess.Member),
                b, request => request.ChangeRoleAsync(workspace.Board.Id, a.Id, UserBoardAccess.Member));

            outcome.First.Succeeded.ShouldBeTrue();
            outcome.Second.ShouldBeConflict(AccessMessages.LastBoardAdmin);
            (await workspace.AdminsAsync()).ShouldBe([a.Id], "A is the board's only Admin");
            (await workspace.RoleAsync(b)).ShouldBe(UserBoardAccess.Member);
            outcome.FirstRequest.Publisher.Published.ShouldBeEmpty("a role change sends no email");
            outcome.SecondRequest.Publisher.Published.ShouldBeEmpty();
            outcome.ShouldCallCacheAndPublisherOnlyOutsideTransactions();
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-503")]
        [Trait("Requirement", "FR-506")]
        [Trait("Requirement", "NFR-501")]
        [Trait("Requirement", "NFR-502")]
        [Trait("Requirement", "NFR-504")]
        public async Task RemoveThenRemove_SecondIsRefused(RelationalProvider provider)
        {
            var (workspace, a, b) = await TwoAdminsAsync(provider);

            var outcome = await MemberChangeRace.RunAsync(workspace.Database,
                a, request => request.RemoveFromBoardAsync(workspace.Board.Id, b.Id),
                b, request => request.RemoveFromBoardAsync(workspace.Board.Id, a.Id));

            outcome.First.Succeeded.ShouldBeTrue();
            outcome.Second.ShouldBeConflict(AccessMessages.LastBoardAdmin);
            (await workspace.AdminsAsync()).ShouldBe([a.Id], "A is the board's only Admin");
            (await workspace.RoleAsync(b)).ShouldBeNull();
            outcome.FirstRequest.Publisher.Published.Select(call => call.Message).ShouldHaveSingleItem().ShouldBeOfType<MemberRemovedFromBoardNotification>();
            outcome.SecondRequest.Publisher.Published.ShouldBeEmpty();
            outcome.ShouldCallCacheAndPublisherOnlyOutsideTransactions();
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-503")]
        [Trait("Requirement", "FR-506")]
        [Trait("Requirement", "NFR-501")]
        [Trait("Requirement", "NFR-502")]
        [Trait("Requirement", "NFR-504")]
        public async Task DemoteThenRemove_SecondIsRefused(RelationalProvider provider)
        {
            var (workspace, a, b) = await TwoAdminsAsync(provider);

            var outcome = await MemberChangeRace.RunAsync(workspace.Database,
                a, request => request.ChangeRoleAsync(workspace.Board.Id, b.Id, UserBoardAccess.Member),
                b, request => request.RemoveFromBoardAsync(workspace.Board.Id, a.Id));

            outcome.First.Succeeded.ShouldBeTrue();
            outcome.Second.ShouldBeConflict(AccessMessages.LastBoardAdmin);
            (await workspace.AdminsAsync()).ShouldBe([a.Id], "A is the board's only Admin");
            (await workspace.RoleAsync(b)).ShouldBe(UserBoardAccess.Member);
            outcome.FirstRequest.Publisher.Published.ShouldBeEmpty("a role change sends no email");
            outcome.SecondRequest.Publisher.Published.ShouldBeEmpty();
            outcome.ShouldCallCacheAndPublisherOnlyOutsideTransactions();
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-503")]
        [Trait("Requirement", "FR-506")]
        [Trait("Requirement", "NFR-501")]
        [Trait("Requirement", "NFR-502")]
        [Trait("Requirement", "NFR-504")]
        public async Task RemoveThenDemote_SecondIsRefused(RelationalProvider provider)
        {
            var (workspace, a, b) = await TwoAdminsAsync(provider);

            var outcome = await MemberChangeRace.RunAsync(workspace.Database,
                a, request => request.RemoveFromBoardAsync(workspace.Board.Id, b.Id),
                b, request => request.ChangeRoleAsync(workspace.Board.Id, a.Id, UserBoardAccess.Member));

            outcome.First.Succeeded.ShouldBeTrue();
            outcome.Second.ShouldBeConflict(AccessMessages.LastBoardAdmin);
            (await workspace.AdminsAsync()).ShouldBe([a.Id], "A is the board's only Admin");
            (await workspace.RoleAsync(b)).ShouldBeNull();
            outcome.FirstRequest.Publisher.Published.Select(call => call.Message).ShouldHaveSingleItem().ShouldBeOfType<MemberRemovedFromBoardNotification>();
            outcome.SecondRequest.Publisher.Published.ShouldBeEmpty();
            outcome.ShouldCallCacheAndPublisherOnlyOutsideTransactions();
        }

        private async Task<(MemberChangeWorkspace Workspace, HarmonyUser A, HarmonyUser B)> TwoAdminsAsync(
            RelationalProvider provider)
        {
            var workspace = await MemberChangeWorkspace.CreateAsync(await databases.GetAsync(provider));
            return (workspace, await workspace.AdminAsync(), await workspace.AdminAsync());
        }
    }
}
