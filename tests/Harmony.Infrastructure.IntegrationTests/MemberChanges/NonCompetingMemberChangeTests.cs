using Harmony.Domain.Enums;
using Harmony.Infrastructure.IntegrationTests.Harness;
using Harmony.Shared.Wrapper;
using Shouldly;
using Xunit;

namespace Harmony.Infrastructure.IntegrationTests.MemberChanges
{
    /// <summary>
    /// US3 of spec #35: member changes that run at the same time but do not break the Admin rule are all stored
    /// (FR-507); a change of a member whom an earlier change removed gets today's non-member answer (FR-508); and a
    /// change in another workspace does not wait (FR-509).
    /// </summary>
    public class NonCompetingMemberChangeTests(RelationalDatabaseFixture databases) : IClassFixture<RelationalDatabaseFixture>
    {
        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-507")]
        [Trait("Requirement", "NFR-502")]
        public async Task TwoDemotions_FourAdmins_BothAreStored(RelationalProvider provider)
        {
            var workspace = await MemberChangeWorkspace.CreateAsync(await databases.GetAsync(provider));
            var a = await workspace.AdminAsync();
            var b = await workspace.AdminAsync();
            var d = await workspace.AdminAsync();
            var e = await workspace.AdminAsync();

            var outcome = await MemberChangeRace.RunAsync(workspace.Database,
                a, request => request.ChangeRoleAsync(workspace.Board.Id, d.Id, UserBoardAccess.Member),
                b, request => request.ChangeRoleAsync(workspace.Board.Id, e.Id, UserBoardAccess.Member));

            outcome.First.Succeeded.ShouldBeTrue();
            outcome.Second.Succeeded.ShouldBeTrue();
            (await workspace.AdminsAsync()).ShouldBe([a.Id, b.Id], ignoreOrder: true);
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-508")]
        [Trait("Requirement", "NFR-502")]
        public async Task WorkspaceRemovalThenDemoteOfSameUser_AnswersNotMember(RelationalProvider provider)
        {
            var workspace = await MemberChangeWorkspace.CreateAsync(await databases.GetAsync(provider));
            var a = await workspace.AdminAsync();
            await workspace.AdminAsync();
            var x = await workspace.AdminAsync();

            var outcome = await MemberChangeRace.RunAsync(workspace.Database,
                workspace.Creator, request => request.RemoveFromWorkspaceAsync(workspace.Workspace.Id, x.Id),
                a, request => request.ChangeRoleAsync(workspace.Board.Id, x.Id, UserBoardAccess.Member));

            outcome.First.Succeeded.ShouldBeTrue();
            ShouldBeNotMemberAnswer(outcome.Second, "User isn't member of the board");
            (await workspace.RoleAsync(x)).ShouldBeNull("no row for X remains on the board");
            outcome.SecondRequest.Publisher.Published.ShouldBeEmpty();
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-508")]
        [Trait("Requirement", "NFR-502")]
        public async Task BoardRemovalThenRemovalOfSameUser_AnswersNotMember(RelationalProvider provider)
        {
            var workspace = await MemberChangeWorkspace.CreateAsync(await databases.GetAsync(provider));
            var a = await workspace.AdminAsync();
            var b = await workspace.AdminAsync();
            var x = await workspace.AdminAsync();

            var outcome = await MemberChangeRace.RunAsync(workspace.Database,
                b, request => request.RemoveFromBoardAsync(workspace.Board.Id, x.Id),
                a, request => request.RemoveFromBoardAsync(workspace.Board.Id, x.Id));

            outcome.First.Succeeded.ShouldBeTrue();
            ShouldBeNotMemberAnswer(outcome.Second, "User doesn't belong to board");
            (await workspace.RoleAsync(x)).ShouldBeNull("no row for X remains on the board");
            outcome.SecondRequest.Publisher.Published.ShouldBeEmpty();
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-509")]
        [Trait("Requirement", "NFR-502")]
        public async Task RoleChange_OtherWorkspaceLocked_DoesNotWait(RelationalProvider provider)
        {
            var database = await databases.GetAsync(provider);
            var first = await MemberChangeWorkspace.CreateAsync(database);
            var a1 = await first.AdminAsync();
            var b1 = await first.AdminAsync();
            var other = await MemberChangeWorkspace.CreateAsync(database);
            var a2 = await other.AdminAsync();
            var b2 = await other.AdminAsync();

            var outcome = await MemberChangeRace.RunAsync(database,
                a1, request => request.ChangeRoleAsync(first.Board.Id, b1.Id, UserBoardAccess.Member),
                a2, request => request.ChangeRoleAsync(other.Board.Id, b2.Id, UserBoardAccess.Member));

            outcome.SecondWaited.ShouldBeFalse("a role change in another workspace should finish while the first is paused");
            outcome.Second.Succeeded.ShouldBeTrue();
            outcome.First.Succeeded.ShouldBeTrue();
        }

        // Today's answer for a user who is not a member of the board: HTTP 200 with Succeeded=false and no code.
        private static void ShouldBeNotMemberAnswer(IResult result, string message)
        {
            result.Succeeded.ShouldBeFalse();
            result.Code.ShouldBe(ResultCode.Ok);
            result.Messages.ShouldBe([message]);
        }
    }
}
