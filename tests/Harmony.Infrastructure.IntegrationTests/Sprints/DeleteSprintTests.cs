using Harmony.Application.Features.Sprints.Commands.DeleteSprint;
using Harmony.Domain.Enums;
using Harmony.Infrastructure.IntegrationTests.Harness;
using Harmony.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace Harmony.Infrastructure.IntegrationTests.Sprints
{
    /// <summary>
    /// Deleting an Idle sprint with the real handler over real repositories (spec #56, FR-626): its issues go to the
    /// backlog, its archived issues and its retrospective lose the link, and the sprint row is gone.
    /// </summary>
    public class DeleteSprintTests(RelationalDatabaseFixture databases) : IClassFixture<RelationalDatabaseFixture>
    {
        private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-626")]
        public async Task Delete_IdleSprintWithIssuesAndRetrospective_MovesUnlinksAndDeletes(RelationalProvider provider)
        {
            var board = await TestBoard.CreateAsync(await databases.GetAsync(provider));
            var todo = await board.Data.ListAsync(board.Board, board.User, category: BoardListCardStatus.TODO);
            var done = await board.Data.ListAsync(board.Board, board.User, position: 1, category: BoardListCardStatus.DONE);
            var sprint = await board.Data.SprintAsync(board.Board, SprintStatus.Idle);
            var backlogIssue = await board.Data.CardAsync(board.User, issueType: board.IssueType, status: CardStatus.Backlog,
                position: 0, serialNumber: 1);
            var a = await board.Data.CardAsync(board.User, todo, board.IssueType, sprint: sprint, serialNumber: 2);
            var b = await board.Data.CardAsync(board.User, done, board.IssueType, sprint: sprint, serialNumber: 3);
            var c = await board.Data.CardAsync(board.User, todo, board.IssueType, CardStatus.Archived, position: 1,
                sprint: sprint, serialNumber: 4);
            var retrospective = await board.Data.RetrospectiveAsync(board.Workspace, board.Board, board.User, sprint);

            await using var request = await SprintLifecycleRequest.StartAsync(board.Database, board.User);
            var result = await request.DeleteAsync(new DeleteSprintCommand(board.Board.Id, sprint.Id), Cancellation);

            result.Succeeded.ShouldBeTrue(string.Join("; ", result.Messages));
            await using var context = board.Database.CreateContext<HarmonyContext>();
            (await context.Sprints.AnyAsync(stored => stored.Id == sprint.Id, Cancellation)).ShouldBeFalse("the sprint should be deleted");

            var cards = await context.Cards.AsNoTracking().IgnoreQueryFilters()
                .Where(card => card.Id == a.Id || card.Id == b.Id || card.Id == c.Id || card.Id == backlogIssue.Id)
                .ToDictionaryAsync(card => card.Id, Cancellation);
            foreach (var moved in new[] { cards[a.Id], cards[b.Id] })
            {
                moved.Status.ShouldBe(CardStatus.Backlog);
                moved.SprintId.ShouldBeNull();
                moved.BoardListId.ShouldBeNull();
                moved.Position.ShouldBeGreaterThan(cards[backlogIssue.Id].Position, "a moved issue goes to the end of the backlog");
            }

            cards[c.Id].Status.ShouldBe(CardStatus.Archived);
            cards[c.Id].SprintId.ShouldBeNull();

            var storedRetrospective = await context.Retrospectives.AsNoTracking().SingleAsync(stored => stored.Id == retrospective.Id, Cancellation);
            storedRetrospective.SprintId.ShouldBeNull();
            (await context.Boards.AnyAsync(stored => stored.Id == retrospective.BoardId, Cancellation)).ShouldBeTrue("the retrospective board stays");
        }
    }
}
