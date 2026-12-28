using Harmony.Application.Constants;
using Harmony.Application.Notifications.Email;
using Harmony.Domain.Enums;
using Harmony.Infrastructure.IntegrationTests.Harness;
using Shouldly;
using Xunit;

namespace Harmony.Infrastructure.IntegrationTests.MemberChanges
{
    /// <summary>
    /// A member change whose request is cancelled as its commit lands, for example because the client disconnected
    /// (spec #35, NFR-504). The change is stored, so the board member list cache is still evicted (spec #27, FR-243),
    /// the email is still published, and the request reports success: what is stored and what follows it agree.
    /// </summary>
    public class CancelledAfterCommitTests(RelationalDatabaseFixture databases) : IClassFixture<RelationalDatabaseFixture>
    {
        [Theory]
        [BothProviders]
        [Trait("Requirement", "NFR-504")]
        [Trait("Requirement", "FR-243")]
        public async Task RoleChange_CancelledAsCommitLands_EvictsAndSucceeds(RelationalProvider provider)
        {
            var workspace = await MemberChangeWorkspace.CreateAsync(await databases.GetAsync(provider));
            var a = await workspace.AdminAsync();
            var b = await workspace.AdminAsync();
            var cancel = new CancelAfterCommitInterceptor();
            await using var request = await MemberChangeRequest.StartAsync(workspace.Database, a, cancel);

            var result = await request.ChangeRoleAsync(workspace.Board.Id, b.Id, UserBoardAccess.Member, cancel.Token);

            cancel.Token.IsCancellationRequested.ShouldBeTrue("the request's token should be cancelled by its commit");
            result.Succeeded.ShouldBeTrue();
            (await workspace.RoleAsync(b)).ShouldBe(UserBoardAccess.Member);
            request.Cache.Evicted.Select(call => call.Key).ShouldBe([CacheKeys.BoardMembers(workspace.Board.Id)]);
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "NFR-504")]
        [Trait("Requirement", "FR-243")]
        public async Task BoardRemoval_CancelledAsCommitLands_EvictsPublishesAndSucceeds(RelationalProvider provider)
        {
            var workspace = await MemberChangeWorkspace.CreateAsync(await databases.GetAsync(provider));
            var a = await workspace.AdminAsync();
            var b = await workspace.AdminAsync();
            var cancel = new CancelAfterCommitInterceptor();
            await using var request = await MemberChangeRequest.StartAsync(workspace.Database, a, cancel);

            var result = await request.RemoveFromBoardAsync(workspace.Board.Id, b.Id, cancel.Token);

            cancel.Token.IsCancellationRequested.ShouldBeTrue("the request's token should be cancelled by its commit");
            result.Succeeded.ShouldBeTrue();
            (await workspace.RoleAsync(b)).ShouldBeNull();
            request.Cache.Evicted.Select(call => call.Key).ShouldBe([CacheKeys.BoardMembers(workspace.Board.Id)]);
            request.Publisher.Published.Select(call => call.Message).ShouldHaveSingleItem().ShouldBeOfType<MemberRemovedFromBoardNotification>();
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "NFR-504")]
        [Trait("Requirement", "FR-243")]
        public async Task WorkspaceRemoval_CancelledAsCommitLands_EvictsPublishesAndSucceeds(RelationalProvider provider)
        {
            var workspace = await MemberChangeWorkspace.CreateAsync(await databases.GetAsync(provider));
            await workspace.AdminAsync();
            var x = await workspace.AdminAsync();
            var cancel = new CancelAfterCommitInterceptor();
            await using var request = await MemberChangeRequest.StartAsync(workspace.Database, workspace.Creator, cancel);

            var result = await request.RemoveFromWorkspaceAsync(workspace.Workspace.Id, x.Id, cancel.Token);

            cancel.Token.IsCancellationRequested.ShouldBeTrue("the request's token should be cancelled by its commit");
            result.Succeeded.ShouldBeTrue();
            (await workspace.IsWorkspaceMemberAsync(x)).ShouldBeFalse();
            request.Cache.Evicted.Select(call => call.Key).ShouldBe([CacheKeys.BoardMembers(workspace.Board.Id)]);
            request.Publisher.Published.Select(call => call.Message).ShouldHaveSingleItem().ShouldBeOfType<MemberRemovedFromWorkspaceNotification>();
        }
    }
}
