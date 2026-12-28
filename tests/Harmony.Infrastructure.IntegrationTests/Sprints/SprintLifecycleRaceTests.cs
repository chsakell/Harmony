using Harmony.Application.Features.Sprints;
using Harmony.Application.Features.Sprints.Commands.CompleteSprint;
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

        // SQL Server reports a command timeout as SqlException -2; Npgsql as an NpgsqlException whose inner exception
        // is a TimeoutException.
        private static bool IsCommandTimeout(Exception exception) =>
            exception is TimeoutException or SqlException { Number: -2 }
            || (exception.InnerException is { } inner && IsCommandTimeout(inner));

        private sealed record SprintRaceOutcome<TFirst, TSecond>(TFirst First, TSecond Second, bool SecondWaited);
    }
}
