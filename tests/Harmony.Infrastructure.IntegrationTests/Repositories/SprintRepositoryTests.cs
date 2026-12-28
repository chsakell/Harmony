using Harmony.Domain.Entities;
using Harmony.Infrastructure.IntegrationTests.Harness;
using Harmony.Infrastructure.Repositories;
using Shouldly;
using Xunit;

namespace Harmony.Infrastructure.IntegrationTests.Repositories
{
    public class SprintRepositoryTests(RelationalDatabaseFixture databases) : IClassFixture<RelationalDatabaseFixture>
    {
        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-627")]
        public async Task GetActiveSprints_MixedStartDates_EarliestFirstEmptyLast(RelationalProvider provider)
        {
            var board = await NewBoardAsync(provider);
            await board.Data.SprintAsync(board.Board, name: "Legacy");
            await board.Data.SprintAsync(board.Board, start: new DateTime(2026, 12, 10), name: "Beta");
            await board.Data.SprintAsync(board.Board, start: new DateTime(2026, 12, 1), name: "Alpha");

            await using var services = new ServiceFactory(board.Database);
            var sprints = await new SprintRepository(services.Context).GetActiveSprints(board.Board.Id);

            sprints.Select(s => s.Name).ShouldBe(["Alpha", "Beta", "Legacy"]);
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-627")]
        public async Task GetActiveSprints_SameStartDate_OrdersByNameIgnoringCase(RelationalProvider provider)
        {
            var board = await NewBoardAsync(provider);
            var start = new DateTime(2026, 12, 1);
            await board.Data.SprintAsync(board.Board, start: start, name: "beta");
            await board.Data.SprintAsync(board.Board, start: start, name: "Gamma");
            var twins = new List<Sprint>
            {
                await board.Data.SprintAsync(board.Board, start: start, name: "Alpha"),
                await board.Data.SprintAsync(board.Board, start: start, name: "ALPHA"),
            };

            await using var services = new ServiceFactory(board.Database);
            var sprints = await new SprintRepository(services.Context).GetActiveSprints(board.Board.Id);

            // Names that differ only in case fall back to the Id.
            var alphas = twins.OrderBy(s => s.Id).Select(s => s.Name);
            sprints.Select(s => s.Name).ShouldBe([.. alphas, "beta", "Gamma"]);
        }

        private async Task<TestBoard> NewBoardAsync(RelationalProvider provider) =>
            await TestBoard.CreateAsync(await databases.GetAsync(provider));
    }
}
