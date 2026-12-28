using Harmony.Application.DTO;
using Harmony.Application.Features.Workspaces.Queries.GetIssueTypes;
using Harmony.Domain.Entities;
using Harmony.Domain.Enums;
using Harmony.Infrastructure.IntegrationTests.Harness;
using Harmony.Persistence.DbContext;
using Harmony.Shared.Wrapper;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Shouldly;
using Xunit;

namespace Harmony.Infrastructure.IntegrationTests.Services
{
    /// <summary>
    /// The card moves that sprint completion shares with the Backlog and Sprint views (spec #56, Flagged concern 4).
    /// The pins hold today's behaviour of both views; the others prove the serial-number tie-break (FR-603) and that a
    /// move of top-level cards reads no cache through the mediator, as a move under the board lock must not (NFR-603).
    /// </summary>
    public class CardServiceMoveTests(RelationalDatabaseFixture databases) : IClassFixture<RelationalDatabaseFixture>
    {
        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-604")]
        public async Task MoveCardsToSprint_ChildCard_DetachesAndTakesFirstIssueType(RelationalProvider provider)
        {
            var board = await NewBoardAsync(provider);
            var story = await board.Data.IssueTypeAsync(board.Board, "Story");
            var sprint = await board.Data.SprintAsync(board.Board);
            var parent = await board.Data.CardAsync(board.User, issueType: board.IssueType, status: CardStatus.Backlog);
            var child = await board.Data.CardAsync(board.User, issueType: board.IssueType, status: CardStatus.Backlog, parent: parent);

            await using (var services = new ServiceFactory(board.Database))
            {
                services.Mediator.Send(Arg.Any<GetIssueTypesQuery>(), Arg.Any<CancellationToken>())
                    .Returns(new ValueTask<IResult<List<IssueTypeDto>>>(
                        Result<List<IssueTypeDto>>.Success([new IssueTypeDto { Id = story.Id, Summary = story.Summary }])));

                var result = await services.CardService.MoveCardsToSprint(board.Board.Id, [child.Id], sprint.Id, board.List.Id);

                result.Succeeded.ShouldBeTrue();
            }

            var moved = await ReadAsync(board.Database, child.Id);
            moved.ShouldSatisfyAllConditions(
                () => moved.ParentCardId.ShouldBeNull(),
                () => moved.IssueTypeId.ShouldBe(story.Id),
                () => moved.SprintId.ShouldBe(sprint.Id),
                () => moved.BoardListId.ShouldBe(board.List.Id),
                () => moved.Status.ShouldBe(CardStatus.Active));
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-604")]
        public async Task MoveCardsToSprint_AppendsAfterListMaximum_StatusActive(RelationalProvider provider)
        {
            var board = await NewBoardAsync(provider);
            var sprint = await board.Data.SprintAsync(board.Board);
            await board.Data.CardAsync(board.User, board.List, board.IssueType, position: 3, sprint: sprint);
            var first = await board.Data.CardAsync(board.User, issueType: board.IssueType, status: CardStatus.Backlog, position: 1);
            var second = await board.Data.CardAsync(board.User, issueType: board.IssueType, status: CardStatus.Backlog, position: 2);

            await using (var services = new ServiceFactory(board.Database))
            {
                var result = await services.CardService.MoveCardsToSprint(board.Board.Id, [second.Id, first.Id], sprint.Id, board.List.Id);

                result.Succeeded.ShouldBeTrue();
            }

            foreach (var (card, position) in new[] { (first, 4), (second, 5) })
            {
                var moved = await ReadAsync(board.Database, card.Id);
                (moved.Position, moved.Status, moved.SprintId, moved.BoardListId)
                    .ShouldBe(((short)position, CardStatus.Active, (Guid?)sprint.Id, (Guid?)board.List.Id));
            }
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-603")]
        public async Task MoveCardsToBacklog_EqualPositions_OrdersBySerialNumber(RelationalProvider provider)
        {
            var board = await NewBoardAsync(provider);
            var sprint = await board.Data.SprintAsync(board.Board);
            // Same position, inserted in descending serial order, so neither insert order nor position gives the
            // expected order by chance.
            var cards = new List<Card>();
            for (var serial = 6; serial >= 1; serial--)
            {
                cards.Add(await board.Data.CardAsync(board.User, board.List, board.IssueType, sprint: sprint, serialNumber: serial));
            }

            await using (var services = new ServiceFactory(board.Database))
            {
                var result = await services.CardService.MoveCardsToBacklog(board.Board.Id, cards.Select(card => card.Id).ToList());

                result.Succeeded.ShouldBeTrue();
            }

            await using var reader = board.Database.CreateContext<HarmonyContext>();
            var ids = cards.Select(card => card.Id).ToList();
            var bySerial = await reader.Cards.AsNoTracking()
                .Where(card => ids.Contains(card.Id))
                .OrderBy(card => card.SerialNumber)
                .Select(card => new { card.Position, card.Status })
                .ToListAsync(TestContext.Current.CancellationToken);
            bySerial.Select(card => card.Position).ShouldBe(new short[] { 1, 2, 3, 4, 5, 6 });
            bySerial.ShouldAllBe(card => card.Status == CardStatus.Backlog);
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "NFR-603")]
        public async Task MoveCardsToSprint_TopLevelCardsOnly_DispatchesNoQuery(RelationalProvider provider)
        {
            var board = await NewBoardAsync(provider);
            var sprint = await board.Data.SprintAsync(board.Board);
            var card = await board.Data.CardAsync(board.User, issueType: board.IssueType, status: CardStatus.Backlog);

            await using var services = new ServiceFactory(board.Database);
            var result = await services.CardService.MoveCardsToSprint(board.Board.Id, [card.Id], sprint.Id, board.List.Id);

            result.Succeeded.ShouldBeTrue();
            services.Mediator.ReceivedCalls().ShouldBeEmpty("a move of top-level cards needs no issue types, so it must not read them through the mediator and its cache");
        }

        private static async Task<Card> ReadAsync(TestDatabase database, Guid cardId)
        {
            await using var reader = database.CreateContext<HarmonyContext>();
            return await reader.Cards.IgnoreQueryFilters().AsNoTracking()
                .SingleAsync(card => card.Id == cardId, TestContext.Current.CancellationToken);
        }

        private async Task<TestBoard> NewBoardAsync(RelationalProvider provider) =>
            await TestBoard.CreateAsync(await databases.GetAsync(provider));
    }
}
