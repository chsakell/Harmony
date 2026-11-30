using System.Net;
using System.Net.Http.Json;
using Harmony.Api.IntegrationTests.Harness;
using Harmony.Domain.Entities;
using Harmony.Domain.Enums;
using Harmony.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace Harmony.Api.IntegrationTests.Membership
{
    /// <summary>
    /// The server decides the owning board from its own data (spec #27, FR-206); every other board item a request
    /// names must be on that board (FR-207); a retrospective board takes its access from its parent board (FR-209).
    /// </summary>
    public class OwningBoardTests(ApiTestHost host)
    {
        [Fact]
        [Trait("Requirement", "FR-206")]
        public async Task StartSprint_BodyBoardOfOtherBoard_StartsOwnSprint()
        {
            var api = await host.GetAsync();
            var own = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            var other = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            await SetSprintStatusAsync(api, own.SprintId, SprintStatus.Idle);
            await SetSprintStatusAsync(api, other.SprintId, SprintStatus.Idle);
            using var client = api.CreateClient(api.Tokens.For(api.Owner));

            using var response = await client.PutAsJsonAsync($"api/Sprints/{own.SprintId}/start",
                new { BoardId = other.BoardId, SprintId = other.SprintId }, TestContext.Current.CancellationToken);

            var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, text);
            (await SprintStatusAsync(api, own.SprintId)).ShouldBe(SprintStatus.Active, "the route names the sprint");
            (await SprintStatusAsync(api, other.SprintId)).ShouldBe(SprintStatus.Idle, "the body's sprint is ignored");
        }

        [Fact]
        [Trait("Requirement", "FR-206")]
        public async Task StartSprint_SprintOfInvisibleBoard_BodyBoardIsCallers_Returns404()
        {
            var api = await host.GetAsync();
            var caller = await TestUsers.CreateAsync(api.Services, "other-team");
            var callers = await FixtureFactory.CreateAsync(api.Services, caller);
            var theirs = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            await SetSprintStatusAsync(api, theirs.SprintId, SprintStatus.Idle);
            using var client = api.CreateClient(api.Tokens.For(caller));

            using var response = await client.PutAsJsonAsync($"api/Sprints/{theirs.SprintId}/start",
                new { BoardId = callers.BoardId, SprintId = theirs.SprintId }, TestContext.Current.CancellationToken);

            await ResponseBodies.ShouldBeNotFoundAsync(response);
            (await SprintStatusAsync(api, theirs.SprintId)).ShouldBe(SprintStatus.Idle);
        }

        [Fact]
        [Trait("Requirement", "FR-207")]
        public async Task MoveCardsToSprint_OneCardFromOtherBoard_Returns404AndMovesNothing()
        {
            var api = await host.GetAsync();
            var own = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            var other = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            var sprintsBefore = await CardSprintsAsync(api, own.CardId, other.CardId);
            using var client = api.CreateClient(api.Tokens.For(api.Owner));

            using var response = await client.PutAsJsonAsync($"api/Board/{own.BoardId}/movecardstosprint",
                new { BoardId = own.BoardId, SprintId = own.SprintId, BoardListId = own.ListId, Cards = new[] { own.CardId, other.CardId } },
                TestContext.Current.CancellationToken);

            await ResponseBodies.ShouldBeNotFoundAsync(response);
            (await CardSprintsAsync(api, own.CardId, other.CardId)).ShouldBe(sprintsBefore);
        }

        [Fact]
        [Trait("Requirement", "FR-207")]
        public async Task EditSprint_SprintOfOtherBoard_Returns404AndSprintUnchanged()
        {
            var api = await host.GetAsync();
            var own = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            var other = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            var nameBefore = await SprintNameAsync(api, other.SprintId);
            using var client = api.CreateClient(api.Tokens.For(api.Owner));

            using var response = await client.PostAsJsonAsync($"api/Board/{own.BoardId}/sprints",
                new
                {
                    BoardId = own.BoardId,
                    SprintId = other.SprintId,
                    Name = "Renamed through another board",
                    Goal = "None",
                    StartDate = "2026-01-01T00:00:00",
                    EndDate = "2026-01-15T00:00:00",
                },
                TestContext.Current.CancellationToken);

            await ResponseBodies.ShouldBeNotFoundAsync(response);
            (await SprintNameAsync(api, other.SprintId)).ShouldBe(nameBefore);
        }

        [Fact]
        [Trait("Requirement", "FR-207")]
        public async Task CreateSprintIssue_ListOfOtherBoard_Returns404()
        {
            var api = await host.GetAsync();
            var own = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            var other = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            var title = $"Issue {Guid.NewGuid():N}";
            using var client = api.CreateClient(api.Tokens.For(api.Owner));

            using var response = await client.PostAsJsonAsync($"api/Sprints/{own.SprintId}/cards",
                new { BoardId = own.BoardId, SprintId = own.SprintId, Title = title, IssueType = new { Id = own.IssueTypeId }, BoardListId = other.ListId },
                TestContext.Current.CancellationToken);

            await ResponseBodies.ShouldBeNotFoundAsync(response);
            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            (await context.Cards.IgnoreQueryFilters().AnyAsync(card => card.Title == title, TestContext.Current.CancellationToken)).ShouldBeFalse();
        }

        [Fact]
        [Trait("Requirement", "FR-209")]
        public async Task Retrospective_NoParentAccess_Returns404()
        {
            var api = await host.GetAsync();
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner, new FixtureOptions(RetrospectiveBoard: true));
            var retrospectiveBoardId = fixture.RetrospectiveBoardId.ShouldNotBeNull();
            await AddBoardMemberAsync(api, retrospectiveBoardId, api.NonMember.Id, UserBoardAccess.Admin);
            using var client = api.CreateClient(api.Tokens.For(api.NonMember));

            using var response = await client.GetAsync($"api/Board/{retrospectiveBoardId}/members", TestContext.Current.CancellationToken);

            await ResponseBodies.ShouldBeNotFoundAsync(response);
        }

        [Fact]
        [Trait("Requirement", "FR-209")]
        public async Task Retrospective_ParentAdmin_ReadsMembers()
        {
            var api = await host.GetAsync();
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner, new FixtureOptions(RetrospectiveBoard: true));
            using var client = api.CreateClient(api.Tokens.For(api.Owner));

            using var response = await client.GetAsync($"api/Board/{fixture.RetrospectiveBoardId}/members", TestContext.Current.CancellationToken);

            var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, text);
            text.ShouldContain("\"succeeded\":true");
        }

        private static async Task SetSprintStatusAsync(ApiTestHost api, Guid sprintId, SprintStatus status)
        {
            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            var sprint = await context.Sprints.SingleAsync(sprint => sprint.Id == sprintId, TestContext.Current.CancellationToken);
            sprint.Status = status;
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        private static async Task<SprintStatus> SprintStatusAsync(ApiTestHost api, Guid sprintId)
        {
            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            return await context.Sprints.Where(sprint => sprint.Id == sprintId).Select(sprint => sprint.Status)
                .SingleAsync(TestContext.Current.CancellationToken);
        }

        private static async Task<string> SprintNameAsync(ApiTestHost api, Guid sprintId)
        {
            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            return await context.Sprints.Where(sprint => sprint.Id == sprintId).Select(sprint => sprint.Name)
                .SingleAsync(TestContext.Current.CancellationToken);
        }

        private static async Task<List<Guid?>> CardSprintsAsync(ApiTestHost api, params Guid[] cardIds)
        {
            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            var sprints = await context.Cards.IgnoreQueryFilters().Where(card => cardIds.Contains(card.Id))
                .ToDictionaryAsync(card => card.Id, card => card.SprintId, TestContext.Current.CancellationToken);
            return cardIds.Select(id => sprints[id]).ToList();
        }

        private static async Task AddBoardMemberAsync(ApiTestHost api, Guid boardId, string userId, UserBoardAccess access)
        {
            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            context.UserBoards.Add(new UserBoard { BoardId = boardId, UserId = userId, Access = access });
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }
    }
}
