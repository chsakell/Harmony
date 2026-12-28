using System.Diagnostics;
using Harmony.Application.Features.Sprints.Commands.CompleteSprint;
using Harmony.Domain.Entities;
using Harmony.Domain.Enums;
using Harmony.Infrastructure.IntegrationTests.Harness;
using Harmony.Persistence.DbContext;
using Harmony.Shared.Wrapper;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace Harmony.Infrastructure.IntegrationTests.Sprints
{
    /// <summary>
    /// Sprint completion over real data (spec #56): where the unfinished issues go, what stays behind, the completion
    /// time, and that a failure stores nothing.
    /// </summary>
    public class CompleteSprintTests(RelationalDatabaseFixture databases) : IClassFixture<RelationalDatabaseFixture>
    {
        private static readonly DateTime NewStart = new(2027, 1, 4, 0, 0, 0, DateTimeKind.Utc);
        private static readonly DateTime NewEnd = new(2027, 1, 15, 0, 0, 0, DateTimeKind.Utc);

        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-603")]
        public async Task Complete_ToBacklog_AppendsByPositionThenSerial(RelationalProvider provider)
        {
            var board = await NewBoardAsync(provider);
            var todo = await board.Data.ListAsync(board.Board, board.User, 1, BoardListCardStatus.TODO);
            var inProgress = await board.Data.ListAsync(board.Board, board.User, 2, BoardListCardStatus.IN_PROGRESS);
            var sprint = await ActiveSprintAsync(board);
            for (short position = 1; position <= 3; position++)
            {
                await board.Data.CardAsync(board.User, issueType: board.IssueType, status: CardStatus.Backlog,
                    position: position, serialNumber: 10 + position);
            }
            var a = await board.Data.CardAsync(board.User, todo, board.IssueType, position: 1, sprint: sprint, serialNumber: 1);
            var b = await board.Data.CardAsync(board.User, inProgress, board.IssueType, position: 0, sprint: sprint, serialNumber: 2);

            var result = await CompleteAsync(board, sprint, c => c.MoveToBacklog = true);

            result.Succeeded.ShouldBeTrue(string.Join("; ", result.Messages));
            var moved = await ReadCardsAsync(board, a.Id, b.Id);
            moved[b.Id].Position.ShouldBe((short)4);
            moved[a.Id].Position.ShouldBe((short)5);
            moved.Values.ShouldAllBe(card => card.Status == CardStatus.Backlog && card.SprintId == null && card.BoardListId == null);
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-604")]
        [Trait("Requirement", "FR-609")]
        public async Task Complete_ToExistingSprint_PutsIssuesInLowestTodoOrInProgressList(RelationalProvider provider)
        {
            var board = await NewBoardAsync(provider);
            // Created out of position order, so a load in insert order would pick In progress.
            var inProgress = await board.Data.ListAsync(board.Board, board.User, 2, BoardListCardStatus.IN_PROGRESS);
            var todo = await board.Data.ListAsync(board.Board, board.User, 1, BoardListCardStatus.TODO);
            var sprint = await ActiveSprintAsync(board);
            var next = await board.Data.SprintAsync(board.Board, SprintStatus.Idle);
            await board.Data.CardAsync(board.User, todo, board.IssueType, position: 0, sprint: next, serialNumber: 20);
            await board.Data.CardAsync(board.User, todo, board.IssueType, position: 1, sprint: next, serialNumber: 21);
            var a = await board.Data.CardAsync(board.User, inProgress, board.IssueType, position: 0, sprint: sprint, serialNumber: 1);

            var result = await CompleteAsync(board, sprint, c => c.MoveToSprintId = next.Id);

            result.Succeeded.ShouldBeTrue(string.Join("; ", result.Messages));
            var moved = (await ReadCardsAsync(board, a.Id))[a.Id];
            moved.SprintId.ShouldBe(next.Id);
            moved.BoardListId.ShouldBe(todo.Id);
            moved.Position.ShouldBe((short)2);
            moved.Status.ShouldBe(CardStatus.Active);
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-607")]
        public async Task Complete_ToNewSprint_CreatesNamedIdleSprintWithDates(RelationalProvider provider)
        {
            var board = await NewBoardAsync(provider);
            var todo = await board.Data.ListAsync(board.Board, board.User, 1, BoardListCardStatus.TODO);
            await board.Data.SprintAsync(board.Board, SprintStatus.Completed);
            await board.Data.SprintAsync(board.Board, SprintStatus.Idle);
            var sprint = await ActiveSprintAsync(board);
            var a = await board.Data.CardAsync(board.User, todo, board.IssueType, sprint: sprint);

            var result = await CompleteAsync(board, sprint, NewSprint);

            result.Succeeded.ShouldBeTrue(string.Join("; ", result.Messages));
            await using var context = board.Database.CreateContext<HarmonyContext>();
            var created = await context.Sprints.SingleAsync(s => s.BoardId == board.Board.Id && s.Name == $"{board.Board.Key} - Sprint 4",
                TestContext.Current.CancellationToken);
            created.Status.ShouldBe(SprintStatus.Idle);
            created.StartDate.ShouldBe(NewStart);
            created.EndDate.ShouldBe(NewEnd);
            (await context.Cards.SingleAsync(c => c.Id == a.Id, TestContext.Current.CancellationToken)).SprintId.ShouldBe(created.Id);
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-610")]
        public async Task Complete_ArchivedAndDoneIssues_StayInCompletedSprint(RelationalProvider provider)
        {
            var board = await NewBoardAsync(provider);
            var todo = await board.Data.ListAsync(board.Board, board.User, 1, BoardListCardStatus.TODO);
            var done = await board.Data.ListAsync(board.Board, board.User, 2, BoardListCardStatus.DONE);
            var sprint = await ActiveSprintAsync(board);
            var archived = await board.Data.CardAsync(board.User, todo, board.IssueType, CardStatus.Archived, sprint: sprint, serialNumber: 1);
            var finished = await board.Data.CardAsync(board.User, done, board.IssueType, sprint: sprint, serialNumber: 2);
            var open = await board.Data.CardAsync(board.User, todo, board.IssueType, sprint: sprint, serialNumber: 3);

            var result = await CompleteAsync(board, sprint, c => c.MoveToBacklog = true);

            result.Succeeded.ShouldBeTrue(string.Join("; ", result.Messages));
            var cards = await ReadCardsAsync(board, archived.Id, finished.Id, open.Id);
            cards[archived.Id].ShouldSatisfyAllConditions(
                card => card.Status.ShouldBe(CardStatus.Archived),
                card => card.SprintId.ShouldBe(sprint.Id),
                card => card.BoardListId.ShouldBe(todo.Id));
            cards[finished.Id].ShouldSatisfyAllConditions(
                card => card.Status.ShouldBe(CardStatus.Active),
                card => card.SprintId.ShouldBe(sprint.Id),
                card => card.BoardListId.ShouldBe(done.Id));
            cards[open.Id].Status.ShouldBe(CardStatus.Backlog);
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-611")]
        public async Task Complete_NoUnfinishedToNewSprint_CreatesEmptySprintWithoutTodoList(RelationalProvider provider)
        {
            var board = await NewBoardAsync(provider);
            var done = await board.Data.ListAsync(board.Board, board.User, 1, BoardListCardStatus.DONE);
            var sprint = await ActiveSprintAsync(board);
            await board.Data.CardAsync(board.User, done, board.IssueType, sprint: sprint);

            var result = await CompleteAsync(board, sprint, NewSprint);

            result.Succeeded.ShouldBeTrue(string.Join("; ", result.Messages));
            await using var context = board.Database.CreateContext<HarmonyContext>();
            (await context.Sprints.SingleAsync(s => s.Id == sprint.Id, TestContext.Current.CancellationToken)).Status
                .ShouldBe(SprintStatus.Completed);
            var created = await context.Sprints.SingleAsync(s => s.BoardId == board.Board.Id && s.Status == SprintStatus.Idle,
                TestContext.Current.CancellationToken);
            created.StartDate.ShouldBe(NewStart);
            (await context.Cards.CountAsync(c => c.SprintId == created.Id, TestContext.Current.CancellationToken)).ShouldBe(0);
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-612")]
        public async Task Complete_StoresDateCompletedFromClock(RelationalProvider provider)
        {
            var board = await NewBoardAsync(provider);
            var sprint = await ActiveSprintAsync(board);
            var now = new DateTimeOffset(2027, 1, 15, 17, 30, 12, TimeSpan.Zero);

            var result = await CompleteAsync(board, sprint, _ => { }, new FixedTimeProvider(now));

            result.Succeeded.ShouldBeTrue(string.Join("; ", result.Messages));
            var stored = await ReadSprintAsync(board, sprint.Id);
            stored.Status.ShouldBe(SprintStatus.Completed);
            stored.DateCompleted.ShouldBe(now.UtcDateTime);
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-613")]
        public async Task Complete_FailsAfterMoves_StoresNothing(RelationalProvider provider)
        {
            var board = await NewBoardAsync(provider);
            var todo = await board.Data.ListAsync(board.Board, board.User, 1, BoardListCardStatus.TODO);
            var sprint = await ActiveSprintAsync(board);
            var a = await board.Data.CardAsync(board.User, todo, board.IssueType, position: 3, sprint: sprint, serialNumber: 1);
            var failure = new FailOnWriteInterceptor("Sprints");
            await using var request = await SprintLifecycleRequest.StartAsync(board.Database, board.User, null, failure);
            var newSprintId = (Guid?)null;

            var thrown = await Should.ThrowAsync<DbUpdateException>(async () =>
            {
                await request.CompleteAsync(Command(board, sprint, NewSprint));
            });

            failure.Failed.ShouldBeTrue($"the forced failure should have fired, but the request failed with: {thrown}");
            thrown.InnerException.ShouldBeOfType<InvalidOperationException>();
            // Inside the transaction the new sprint and the move were already stored when the UPDATE of Sprints failed.
            var tracked = request.Context.ChangeTracker.Entries<Sprint>().Select(entry => entry.Entity)
                .SingleOrDefault(s => s.Id != sprint.Id);
            tracked.ShouldNotBeNull("the new sprint should have been inserted before the failure");
            newSprintId = tracked.Id;
            request.Context.ChangeTracker.Entries<Card>().Single(entry => entry.Entity.Id == a.Id).Entity.SprintId
                .ShouldBe(newSprintId, "the issue should have been moved before the failure");

            await using var context = board.Database.CreateContext<HarmonyContext>();
            (await context.Sprints.AnyAsync(s => s.Id == newSprintId, TestContext.Current.CancellationToken)).ShouldBeFalse();
            var stored = await context.Sprints.SingleAsync(s => s.Id == sprint.Id, TestContext.Current.CancellationToken);
            stored.Status.ShouldBe(SprintStatus.Active);
            stored.DateCompleted.ShouldBeNull();
            var card = await context.Cards.SingleAsync(c => c.Id == a.Id, TestContext.Current.CancellationToken);
            card.SprintId.ShouldBe(sprint.Id);
            card.BoardListId.ShouldBe(todo.Id);
            card.Position.ShouldBe((short)3);
            card.Status.ShouldBe(CardStatus.Active);
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "NFR-603")]
        public async Task Complete_ToExistingSprint_CallsNoMediator(RelationalProvider provider)
        {
            var board = await NewBoardAsync(provider);
            var todo = await board.Data.ListAsync(board.Board, board.User, 1, BoardListCardStatus.TODO);
            var sprint = await ActiveSprintAsync(board);
            var next = await board.Data.SprintAsync(board.Board, SprintStatus.Idle);
            await board.Data.CardAsync(board.User, todo, board.IssueType, sprint: sprint);

            // The request's mediator throws on any call, so a dispatched command or query fails the completion.
            var result = await CompleteAsync(board, sprint, c => c.MoveToSprintId = next.Id);

            result.Succeeded.ShouldBeTrue(string.Join("; ", result.Messages));
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "NFR-605")]
        public async Task Complete_500UnfinishedIssues_StoresWithinBound(RelationalProvider provider)
        {
            var board = await NewBoardAsync(provider);
            var todo = await board.Data.ListAsync(board.Board, board.User, 1, BoardListCardStatus.TODO);
            var sprint = await ActiveSprintAsync(board);
            await using (var seed = board.Database.CreateContext<HarmonyContext>())
            {
                for (var i = 0; i < 500; i++)
                {
                    seed.Cards.Add(new Card
                    {
                        Id = Guid.NewGuid(),
                        Title = $"Issue {i}",
                        UserId = board.User.Id,
                        BoardListId = todo.Id,
                        IssueTypeId = board.IssueType.Id,
                        Status = CardStatus.Active,
                        Position = (short)i,
                        SprintId = sprint.Id,
                        SerialNumber = i + 1,
                    });
                }
                await seed.SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            var stopwatch = Stopwatch.StartNew();
            var result = await CompleteAsync(board, sprint, c => c.MoveToBacklog = true);
            stopwatch.Stop();

            TestContext.Current.SendDiagnosticMessage($"{provider}: completing a sprint with 500 unfinished issues took {stopwatch.ElapsedMilliseconds} ms.");
            result.Succeeded.ShouldBeTrue(string.Join("; ", result.Messages));
            stopwatch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(10));
            await using var context = board.Database.CreateContext<HarmonyContext>();
            (await context.Cards.CountAsync(c => c.SprintId == sprint.Id, TestContext.Current.CancellationToken)).ShouldBe(0);
        }

        private static void NewSprint(CompleteSprintCommand command)
        {
            command.CreateNewSprint = true;
            command.NewSprintStartDate = NewStart;
            command.NewSprintEndDate = NewEnd;
        }

        private static CompleteSprintCommand Command(TestBoard board, Sprint sprint, Action<CompleteSprintCommand> options)
        {
            var command = new CompleteSprintCommand(board.Board.Id, sprint.Id);
            options(command);
            return command;
        }

        private static async Task<Result<bool>> CompleteAsync(TestBoard board, Sprint sprint,
            Action<CompleteSprintCommand> options, TimeProvider? clock = null)
        {
            await using var request = await SprintLifecycleRequest.StartAsync(board.Database, board.User, clock);
            return await request.CompleteAsync(Command(board, sprint, options));
        }

        private static Task<Sprint> ActiveSprintAsync(TestBoard board) =>
            board.Data.SprintAsync(board.Board, SprintStatus.Active, new DateTime(2026, 12, 14, 0, 0, 0, DateTimeKind.Utc),
                new DateTime(2026, 12, 28, 0, 0, 0, DateTimeKind.Utc));

        private static async Task<Dictionary<Guid, Card>> ReadCardsAsync(TestBoard board, params Guid[] ids)
        {
            await using var context = board.Database.CreateContext<HarmonyContext>();
            return await context.Cards.Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, TestContext.Current.CancellationToken);
        }

        private static async Task<Sprint> ReadSprintAsync(TestBoard board, Guid id)
        {
            await using var context = board.Database.CreateContext<HarmonyContext>();
            return await context.Sprints.SingleAsync(s => s.Id == id, TestContext.Current.CancellationToken);
        }

        private async Task<TestBoard> NewBoardAsync(RelationalProvider provider) =>
            await TestBoard.CreateAsync(await databases.GetAsync(provider));
    }
}
