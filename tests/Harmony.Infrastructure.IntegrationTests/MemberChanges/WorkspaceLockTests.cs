using Harmony.Domain.Entities;
using Harmony.Domain.Enums;
using Harmony.Infrastructure.IntegrationTests.Harness;
using Harmony.Infrastructure.Persistence;
using Harmony.Infrastructure.Repositories;
using Harmony.Application.Contracts.Services.Identity;
using Harmony.Persistence.DbContext;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Shouldly;
using Xunit;

namespace Harmony.Infrastructure.IntegrationTests.MemberChanges
{
    /// <summary>
    /// The workspace lock of spec #35 on its own: it makes a second lock of the same workspace wait on the workspace's
    /// row (FR-501), and it does not make plain reads of that row or foreign-key checks on it wait (NFR-509).
    /// </summary>
    public class WorkspaceLockTests(RelationalDatabaseFixture databases) : IClassFixture<RelationalDatabaseFixture>
    {
        [Theory]
        [BothProviders]
        [Trait("Requirement", "NFR-509")]
        public async Task WorkspaceLock_Held_PlainReadOfWorkspaceAndBoardsDoesNotWait(RelationalProvider provider)
        {
            var workspace = await MemberChangeWorkspace.CreateAsync(await databases.GetAsync(provider));
            await using var holder = workspace.Database.CreateContext<HarmonyContext>();
            await using var held = await new WorkspaceLock(holder).BeginAsync(workspace.Workspace.Id, TestContext.Current.CancellationToken);

            await using var reader = workspace.Database.CreateContext<HarmonyContext>();
            var read = await BoundedWait.ForAsync(
                new WorkspaceRepository(reader, Substitute.For<IUserService>()).GetAsync(workspace.Workspace.Id),
                "a plain read of the locked workspace");
            var boards = await BoundedWait.ForAsync(
                new UserWorkspaceRepository(reader).GetUserWorkspaceBoardsQuery(workspace.Workspace.Id, workspace.Creator.Id).ToListAsync(TestContext.Current.CancellationToken),
                "a read of the locked workspace's boards");

            read.ShouldNotBeNull();
            boards.Select(board => board.Id).ShouldContain(workspace.Board.Id);
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "NFR-509")]
        public async Task WorkspaceLock_Held_BoardCreateAndWorkspaceMemberInsertDoNotWait(RelationalProvider provider)
        {
            var workspace = await MemberChangeWorkspace.CreateAsync(await databases.GetAsync(provider));
            var newMember = await workspace.Data.UserAsync();
            await using var holder = workspace.Database.CreateContext<HarmonyContext>();
            await using var held = await new WorkspaceLock(holder).BeginAsync(workspace.Workspace.Id, TestContext.Current.CancellationToken);

            await using var writer = workspace.Database.CreateContext<HarmonyContext>();
            var board = new Board
            {
                Id = Guid.NewGuid(),
                Title = "Board created under the lock",
                Description = "Integration test board",
                UserId = workspace.Creator.Id,
                WorkspaceId = workspace.Workspace.Id,
                Visibility = BoardVisibility.Workspace,
                Type = BoardType.Kanban,
                Key = $"L{Guid.NewGuid():N}"[..6].ToUpperInvariant(),
            };
            (await BoundedWait.ForAsync(new BoardRepository(writer).CreateAsync(board), "a board insert into the locked workspace"))
                .ShouldBeGreaterThan(0);
            (await BoundedWait.ForAsync(
                    new UserWorkspaceRepository(writer).CreateAsync(new UserWorkspace { WorkspaceId = workspace.Workspace.Id, UserId = newMember.Id }),
                    "a workspace member insert into the locked workspace"))
                .ShouldBeGreaterThan(0);
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-501")]
        [Trait("Requirement", "NFR-502")]
        public async Task WorkspaceLock_HeldByOther_SecondBeginWaitsOnWorkspaceRow(RelationalProvider provider)
        {
            var workspace = await MemberChangeWorkspace.CreateAsync(await databases.GetAsync(provider));
            var probe = new LockWaitProbe(workspace.Database);
            await using var holder = workspace.Database.CreateContext<HarmonyContext>();
            var held = await new WorkspaceLock(holder).BeginAsync(workspace.Workspace.Id, TestContext.Current.CancellationToken);

            await using var waiter = await MemberChangeRequest.StartAsync(workspace.Database, workspace.Creator);
            var second = new WorkspaceLock(waiter.Context).BeginAsync(workspace.Workspace.Id, TestContext.Current.CancellationToken);

            await BoundedWait.UntilAsync(() => probe.IsWaitingOnWorkspaceRowAsync(waiter.BackendId),
                "the second lock to wait on the Workspaces row");
            second.IsCompleted.ShouldBeFalse("the second lock should wait while the first is held");

            await held.DisposeAsync();
            await using var acquired = await BoundedWait.ForAsync(second, "the second lock after the first was released");
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "NFR-506")]
        public async Task RoleChange_LockWaitTimesOut_FailsAndStoresNothing(RelationalProvider provider)
        {
            var workspace = await MemberChangeWorkspace.CreateAsync(await databases.GetAsync(provider));
            var a = await workspace.AdminAsync();
            var b = await workspace.AdminAsync();
            await using var holder = workspace.Database.CreateContext<HarmonyContext>();
            await using var held = await new WorkspaceLock(holder).BeginAsync(workspace.Workspace.Id, TestContext.Current.CancellationToken);

            await using var request = await MemberChangeRequest.StartAsync(workspace.Database, a);
            request.Context.Database.SetCommandTimeout(2);
            var failure = await BoundedWait.ForAsync(
                Should.ThrowAsync<Exception>(() => request.ChangeRoleAsync(workspace.Board.Id, b.Id, UserBoardAccess.Member)),
                "the role change to fail when its lock wait timed out");

            IsCommandTimeout(failure).ShouldBeTrue($"the role change should fail because its lock wait timed out, but it failed with: {failure}");
            (await workspace.RoleAsync(b)).ShouldBe(UserBoardAccess.Admin);
            request.Cache.Evicted.ShouldBeEmpty();
            request.Publisher.Published.ShouldBeEmpty();
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "NFR-506")]
        [Trait("Requirement", "NFR-502")]
        public async Task RoleChange_DatabaseEndsWaitingSession_FailsAndStoresNothing(RelationalProvider provider)
        {
            var workspace = await MemberChangeWorkspace.CreateAsync(await databases.GetAsync(provider));
            var a = await workspace.AdminAsync();
            var b = await workspace.AdminAsync();
            var probe = new LockWaitProbe(workspace.Database);
            await using var holder = workspace.Database.CreateContext<HarmonyContext>();
            await using var held = await new WorkspaceLock(holder).BeginAsync(workspace.Workspace.Id, TestContext.Current.CancellationToken);

            await using var request = await MemberChangeRequest.StartAsync(workspace.Database, a);
            var roleChange = Task.Run(() => request.ChangeRoleAsync(workspace.Board.Id, b.Id, UserBoardAccess.Member));
            await BoundedWait.UntilAsync(() => probe.IsWaitingOnWorkspaceRowAsync(request.BackendId),
                "the role change to wait on the Workspaces row");

            await DatabaseSession.TerminateAsync(workspace.Database, request.BackendId);
            await BoundedWait.ForAsync(Should.ThrowAsync<Exception>(() => roleChange),
                "the role change to fail when the database ended its session");

            await held.DisposeAsync();
            (await workspace.RoleAsync(b)).ShouldBe(UserBoardAccess.Admin);
            request.Cache.Evicted.ShouldBeEmpty();
            request.Publisher.Published.ShouldBeEmpty();
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-501")]
        public async Task WorkspaceLock_UnknownWorkspace_ThrowsAndLeavesNoTransaction(RelationalProvider provider)
        {
            var database = await databases.GetAsync(provider);
            await using var context = database.CreateContext<HarmonyContext>();
            var unknown = Guid.NewGuid();

            var failure = await Should.ThrowAsync<InvalidOperationException>(
                () => new WorkspaceLock(context).BeginAsync(unknown, TestContext.Current.CancellationToken));

            failure.Message.ShouldContain(unknown.ToString());
            context.Database.CurrentTransaction.ShouldBeNull("a failed lock should not leave its transaction open");
        }

        // SQL Server reports a command timeout as SqlException -2; Npgsql as an NpgsqlException whose inner exception
        // is a TimeoutException.
        private static bool IsCommandTimeout(Exception exception) =>
            exception is TimeoutException or SqlException { Number: -2 }
            || (exception.InnerException is { } inner && IsCommandTimeout(inner));
    }
}
