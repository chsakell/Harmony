using Harmony.Application.Contracts.Services;
using Harmony.Domain.Entities;
using Harmony.Domain.Enums;
using Harmony.Infrastructure.IntegrationTests.Harness;
using Harmony.Infrastructure.Persistence;
using Harmony.Infrastructure.Repositories;
using Harmony.Persistence.DbContext;
using Harmony.Persistence.Identity;
using NSubstitute;
using Shouldly;
using Xunit;

namespace Harmony.Infrastructure.IntegrationTests.Sprints
{
    /// <summary>
    /// The board lock of spec #56 on its own: it makes a second lock of the same board wait on the board's row
    /// (FR-614), and it does not make the foreign-key checks of sprint and card inserts on that board wait (NFR-603).
    /// </summary>
    public class BoardLockTests(RelationalDatabaseFixture databases) : IClassFixture<RelationalDatabaseFixture>
    {
        [Theory]
        [BothProviders]
        [Trait("Requirement", "NFR-603")]
        [Trait("Requirement", "FR-614")]
        public async Task BoardLock_HeldByOther_SecondBeginWaitsOnBoardRow(RelationalProvider provider)
        {
            var (database, owner, board) = await BoardAsync(provider);
            var probe = new LockWaitProbe(database);
            await using var holder = database.CreateContext<HarmonyContext>();
            var held = await new BoardLock(holder).BeginAsync(board.Id, TestContext.Current.CancellationToken);

            await using var waiter = await MemberChangeRequest.StartAsync(database, owner);
            var second = new BoardLock(waiter.Context).BeginAsync(board.Id, TestContext.Current.CancellationToken);

            await BoundedWait.UntilAsync(() => probe.IsWaitingOnRowAsync(waiter.BackendId, "Boards"),
                "the second lock to wait on the Boards row");
            second.IsCompleted.ShouldBeFalse("the second lock should wait while the first is held");

            await held.DisposeAsync();
            await using var acquired = await BoundedWait.ForAsync(second, "the second lock after the first was released");
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "NFR-603")]
        public async Task BoardLock_UnknownBoard_ThrowsAndLeavesNoTransaction(RelationalProvider provider)
        {
            var database = await databases.GetAsync(provider);
            await using var context = database.CreateContext<HarmonyContext>();
            var unknown = Guid.NewGuid();

            var failure = await Should.ThrowAsync<InvalidOperationException>(
                () => new BoardLock(context).BeginAsync(unknown, TestContext.Current.CancellationToken));

            failure.Message.ShouldContain(unknown.ToString());
            context.Database.CurrentTransaction.ShouldBeNull("a failed lock should not leave its transaction open");
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "NFR-603")]
        public async Task BoardLock_Held_SprintInsertOnSameBoardDoesNotWait(RelationalProvider provider)
        {
            var (database, owner, board) = await BoardAsync(provider);
            var data = new TestData(database);
            var list = await data.ListAsync(board, owner);
            await using var holder = database.CreateContext<HarmonyContext>();
            await using var held = await new BoardLock(holder).BeginAsync(board.Id, TestContext.Current.CancellationToken);

            await using var writer = database.CreateContext<HarmonyContext>();
            var sprint = new Sprint { Id = Guid.NewGuid(), Name = "Sprint created under the lock", BoardId = board.Id, Status = SprintStatus.Idle };
            (await BoundedWait.ForAsync(new SprintRepository(writer).CreateAsync(sprint), "a sprint insert into the locked board"))
                .ShouldBeGreaterThan(0);
            var card = new Card
            {
                Id = Guid.NewGuid(),
                Title = "Card created under the lock",
                UserId = owner.Id,
                BoardListId = list.Id,
                SprintId = sprint.Id,
                Status = CardStatus.Active,
                SerialNumber = 1,
            };
            (await BoundedWait.ForAsync(new CardRepository(writer, Substitute.For<ICacheService>()).CreateAsync(card),
                    "a card insert into the locked board's sprint"))
                .ShouldBeGreaterThan(0);
        }

        private async Task<(TestDatabase Database, HarmonyUser Owner, Board Board)> BoardAsync(RelationalProvider provider)
        {
            var database = await databases.GetAsync(provider);
            var data = new TestData(database);
            var owner = await data.UserAsync();
            var workspace = await data.WorkspaceAsync(owner);
            var board = await data.BoardAsync(workspace, owner);
            return (database, owner, board);
        }
    }
}
