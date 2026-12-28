using Harmony.Application.Features.Sprints;
using Harmony.Application.Features.Sprints.Commands.CompleteSprint;
using Harmony.Application.Features.Sprints.Commands.DeleteSprint;
using Harmony.Domain.Entities;
using Harmony.Domain.Enums;
using Harmony.Infrastructure.IntegrationTests.Harness;
using Harmony.Infrastructure.IntegrationTests.MemberChanges;
using Harmony.Infrastructure.Persistence;
using Harmony.Persistence.DbContext;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace Harmony.Infrastructure.IntegrationTests.Sprints
{
    /// <summary>
    /// Two sprint lifecycle actions on one board that arrive together (spec #56, FR-614, NFR-604). The first request is
    /// paused at its first write to <c>Sprints</c> or <c>Cards</c>, the second starts, and the first is released once
    /// the database reports the second waiting on the board's row (or the second has finished, which fails the test).
    /// </summary>
    public class SprintLifecycleRaceTests(RelationalDatabaseFixture databases) : IClassFixture<RelationalDatabaseFixture>
    {
        private static readonly DateTime Start = new(2027, 1, 4, 0, 0, 0, DateTimeKind.Utc);
        private static readonly DateTime End = new(2027, 1, 15, 0, 0, 0, DateTimeKind.Utc);

        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-614")]
        public async Task TwoCompletions_SameSprint_SecondIsRefused(RelationalProvider provider)
        {
            var board = await TestBoard.CreateAsync(await databases.GetAsync(provider));
            var sprint = await board.Data.SprintAsync(board.Board, SprintStatus.Active, Start, End);

            var outcome = await RunAsync(board,
                first => first.CompleteAsync(new CompleteSprintCommand(board.Board.Id, sprint.Id)),
                second => second.CompleteAsync(new CompleteSprintCommand(board.Board.Id, sprint.Id)));

            outcome.SecondWaited.ShouldBeTrue("the second completion should wait on the board's row");
            outcome.First.Succeeded.ShouldBeTrue(string.Join("; ", outcome.First.Messages));
            outcome.Second.ShouldBeConflict(SprintLifecycleMessages.OnlyActiveCompletes);
            (await StoredAsync(board, sprint.Id)).Status.ShouldBe(SprintStatus.Completed);
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "NFR-604")]
        public async Task Complete_LockWaitTimesOut_FailsAndStoresNothing(RelationalProvider provider)
        {
            var board = await TestBoard.CreateAsync(await databases.GetAsync(provider));
            var sprint = await board.Data.SprintAsync(board.Board, SprintStatus.Active, Start, End);
            await using var holder = board.Database.CreateContext<HarmonyContext>();
            await using var held = await new BoardLock(holder).BeginAsync(board.Board.Id, TestContext.Current.CancellationToken);

            await using var request = await SprintLifecycleRequest.StartAsync(board.Database, board.User);
            request.Context.Database.SetCommandTimeout(2);
            var failure = await BoundedWait.ForAsync(
                Should.ThrowAsync<Exception>(() => request.CompleteAsync(new CompleteSprintCommand(board.Board.Id, sprint.Id))),
                "the completion to fail when its lock wait timed out");

            IsCommandTimeout(failure).ShouldBeTrue($"the completion should fail because its lock wait timed out, but it failed with: {failure}");
            await held.DisposeAsync();
            var stored = await StoredAsync(board, sprint.Id);
            stored.Status.ShouldBe(SprintStatus.Active);
            stored.DateCompleted.ShouldBeNull();
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-614")]
        public async Task DeleteThenCompleteToIt_CompletionIsRefused(RelationalProvider provider)
        {
            var board = await TestBoard.CreateAsync(await databases.GetAsync(provider));
            await board.Data.ListAsync(board.Board, board.User, category: BoardListCardStatus.TODO);
            var active = await board.Data.SprintAsync(board.Board, SprintStatus.Active, Start, End);
            var idle = await board.Data.SprintAsync(board.Board, SprintStatus.Idle, Start, End);
            var issue = await board.Data.CardAsync(board.User, board.List, board.IssueType, sprint: active);
            await board.Data.CardAsync(board.User, board.List, board.IssueType, sprint: idle, serialNumber: 2);

            var outcome = await RunAsync(board,
                first => first.DeleteAsync(new DeleteSprintCommand(board.Board.Id, idle.Id)),
                second => second.CompleteAsync(new CompleteSprintCommand(board.Board.Id, active.Id) { MoveToSprintId = idle.Id }));

            outcome.SecondWaited.ShouldBeTrue("the completion should wait on the board's row");
            outcome.First.Succeeded.ShouldBeTrue(string.Join("; ", outcome.First.Messages));
            // The destination no longer exists (FR-605).
            outcome.Second.ShouldBeConflict(SprintLifecycleMessages.ChooseOpenDestination);
            (await StoredAsync(board, active.Id)).Status.ShouldBe(SprintStatus.Active);
            (await StoredIssueAsync(board, issue.Id)).SprintId.ShouldBe(active.Id);
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-614")]
        public async Task CompleteToItThenDelete_DeleteMovesArrivedIssuesToBacklog(RelationalProvider provider)
        {
            var board = await TestBoard.CreateAsync(await databases.GetAsync(provider));
            var todo = await board.Data.ListAsync(board.Board, board.User, category: BoardListCardStatus.TODO);
            var active = await board.Data.SprintAsync(board.Board, SprintStatus.Active, Start, End);
            var idle = await board.Data.SprintAsync(board.Board, SprintStatus.Idle, Start, End);
            var issue = await board.Data.CardAsync(board.User, todo, board.IssueType, sprint: active);

            var outcome = await RunAsync(board,
                first => first.CompleteAsync(new CompleteSprintCommand(board.Board.Id, active.Id) { MoveToSprintId = idle.Id }),
                second => second.DeleteAsync(new DeleteSprintCommand(board.Board.Id, idle.Id)));

            outcome.SecondWaited.ShouldBeTrue("the delete should wait on the board's row");
            outcome.First.Succeeded.ShouldBeTrue(string.Join("; ", outcome.First.Messages));
            outcome.Second.Succeeded.ShouldBeTrue(string.Join("; ", outcome.Second.Messages));
            (await StoredAsync(board, active.Id)).Status.ShouldBe(SprintStatus.Completed);
            var stored = await StoredIssueAsync(board, issue.Id);
            stored.SprintId.ShouldBeNull("no issue may point at a deleted sprint");
            stored.Status.ShouldBe(CardStatus.Backlog);
            stored.BoardListId.ShouldBeNull();
        }

        /// <summary>
        /// Runs two lifecycle requests of the board owner so that they compete. No step waits on a fixed delay.
        /// </summary>
        private static async Task<SprintRaceOutcome<TFirst, TSecond>> RunAsync<TFirst, TSecond>(TestBoard board,
            Func<SprintLifecycleRequest, Task<TFirst>> first, Func<SprintLifecycleRequest, Task<TSecond>> second)
        {
            var pause = new PauseAtFirstWriteInterceptor("Sprints", "Cards");
            await using var firstRequest = await SprintLifecycleRequest.StartAsync(board.Database, board.User, interceptors: pause);
            await using var secondRequest = await SprintLifecycleRequest.StartAsync(board.Database, board.User);
            var probe = new LockWaitProbe(board.Database);

            var firstTask = Task.Run(() => first(firstRequest));
            try
            {
                await BoundedWait.ForAsync(Task.WhenAny(pause.Paused, firstTask), "the first request to pause at its first write");
                if (!pause.Paused.IsCompleted)
                {
                    throw new InvalidOperationException($"The first request finished without a write: {await firstTask}.");
                }

                var secondTask = Task.Run(() => second(secondRequest));
                await BoundedWait.UntilAsync(
                    async () => secondTask.IsCompleted || await probe.IsWaitingOnRowAsync(secondRequest.BackendId, "Boards"),
                    "the second request to finish or to wait on the board's row");
                var secondWaited = !secondTask.IsCompleted;

                pause.Release();
                var firstResult = await BoundedWait.ForAsync(firstTask, "the first request to finish after its release");
                var secondResult = await BoundedWait.ForAsync(secondTask, "the second request to finish after the first");

                return new SprintRaceOutcome<TFirst, TSecond>(firstResult, secondResult, secondWaited);
            }
            finally
            {
                pause.Release();
            }
        }

        private static async Task<Sprint> StoredAsync(TestBoard board, Guid sprintId)
        {
            await using var context = board.Database.CreateContext<HarmonyContext>();
            return await context.Sprints.AsNoTracking().SingleAsync(sprint => sprint.Id == sprintId);
        }

        private static async Task<Card> StoredIssueAsync(TestBoard board, Guid cardId)
        {
            await using var context = board.Database.CreateContext<HarmonyContext>();
            return await context.Cards.AsNoTracking().SingleAsync(card => card.Id == cardId);
        }

        // SQL Server reports a command timeout as SqlException -2; Npgsql as an NpgsqlException whose inner exception
        // is a TimeoutException.
        private static bool IsCommandTimeout(Exception exception) =>
            exception is TimeoutException or SqlException { Number: -2 }
            || (exception.InnerException is { } inner && IsCommandTimeout(inner));

        private sealed record SprintRaceOutcome<TFirst, TSecond>(TFirst First, TSecond Second, bool SecondWaited);
    }
}
