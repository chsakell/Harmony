using Harmony.Api.IntegrationTests.Harness;
using Harmony.Application.Authorization;
using Harmony.Application.Features.Boards.Queries.Get;
using Harmony.Application.Features.Cards.Commands.MoveToSprint;
using Harmony.Application.Features.Lists.Commands.UpdateListItemChecked;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace Harmony.Api.IntegrationTests.Membership
{
    /// <summary>
    /// Checking access adds at most 3 database commands for one declared ID, plus at most 1 for each further one
    /// (spec #27, NFR-203). Each case runs the authorization step's decision for the owner in a scope of the host and
    /// counts the commands sent while it runs.
    /// </summary>
    public class AccessQueryCountTests(ApiTestHost host)
    {
        /// <summary><c>POST api/Board/{id}/load</c>: one declared ID, the board.</summary>
        [Fact]
        [Trait("Requirement", "NFR-203")]
        public async Task Authorize_GetBoardQuery_AddsAtMost3Commands()
        {
            var api = await host.GetAsync();
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner);

            await AuthorizeWithinAsync(api, new GetBoardQuery { BoardId = fixture.BoardId }, budget: 3);
        }

        /// <summary><c>PUT api/CheckListItems/{id}/checked</c>: the item (the longest chain to its board) and its card.</summary>
        [Fact]
        [Trait("Requirement", "NFR-203")]
        public async Task Authorize_UpdateListItemCheckedCommand_AddsAtMost4Commands()
        {
            var api = await host.GetAsync();
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner);

            await AuthorizeWithinAsync(api, new UpdateListItemCheckedCommand(fixture.ChecklistItemId, true, fixture.CardId), budget: 4);
        }

        /// <summary><c>PUT api/Board/{id}/movecardstosprint</c> with two cards: the board, the sprint, the list and the cards.</summary>
        [Fact]
        [Trait("Requirement", "NFR-203")]
        public async Task Authorize_MoveToSprintCommandWithTwoCards_AddsAtMost6Commands()
        {
            var api = await host.GetAsync();
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner);

            await AuthorizeWithinAsync(api,
                new MoveToSprintCommand(fixture.BoardId, fixture.SprintId, fixture.ListId, [fixture.CardId, fixture.Card2Id]), budget: 6);
        }

        private static async Task AuthorizeWithinAsync(ApiTestHost api, IResourceRequest request, int budget)
        {
            using var scope = api.Services.CreateScope();
            var authorizer = scope.ServiceProvider.GetRequiredService<IResourceAuthorizer>();

            using var counting = api.Commands.Begin();
            var decision = await authorizer.AuthorizeAsync(request, api.Owner.Id);

            decision.Outcome.ShouldBe(AccessOutcome.Allowed, "the owner may send every request of the fixture");
            counting.Commands.ShouldNotBeEmpty("the check reads the database, so counting must see its commands");
            counting.Commands.Count.ShouldBeLessThanOrEqualTo(budget,
                $"{request.GetType().Name} sent {counting.Commands.Count} commands:{Environment.NewLine}"
                + string.Join(Environment.NewLine + Environment.NewLine, counting.Commands));
        }
    }
}
