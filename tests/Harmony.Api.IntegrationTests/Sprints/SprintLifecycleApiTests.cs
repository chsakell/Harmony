using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Harmony.Api.IntegrationTests.Harness;
using Harmony.Api.IntegrationTests.Membership;
using Harmony.Application.Features.Sprints;
using Harmony.Domain.Entities;
using Harmony.Domain.Enums;
using Harmony.Persistence.DbContext;
using Harmony.Shared.Wrapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace Harmony.Api.IntegrationTests.Sprints
{
    /// <summary>
    /// The HTTP status of one refusal of each sprint lifecycle action (spec #56, NFR-602): a rule refusal is a 409
    /// with the rule's message, an input refusal is a 200 with <c>succeeded</c> false, and neither is a 5xx.
    /// </summary>
    public class SprintLifecycleApiTests(ApiTestHost host)
    {
        private static readonly DateTime Start = new(2027, 1, 4, 0, 0, 0, DateTimeKind.Utc);
        private static readonly DateTime End = new(2027, 1, 18, 0, 0, 0, DateTimeKind.Utc);

        [Fact]
        [Trait("Requirement", "NFR-602")]
        [Trait("Requirement", "FR-615")]
        public async Task Start_ActiveSprint_Returns409()
        {
            var (api, fixture) = await ArrangeAsync(SprintStatus.Active);
            using var client = api.CreateClient(api.Tokens.For(api.Owner));

            using var response = await client.PutAsJsonAsync($"api/Sprints/{fixture.SprintId}/start",
                new { fixture.BoardId, fixture.SprintId }, TestContext.Current.CancellationToken);

            await ResponseBodies.ShouldBeRefusalAsync(response, HttpStatusCode.Conflict, ResultCode.Conflict,
                SprintLifecycleMessages.OnlyIdleStarts);
            (await SprintAsync(api, fixture.SprintId)).ShouldNotBeNull().Status.ShouldBe(SprintStatus.Active);
        }

        [Fact]
        [Trait("Requirement", "NFR-602")]
        [Trait("Requirement", "FR-601")]
        public async Task Complete_IdleSprint_Returns409()
        {
            var (api, fixture) = await ArrangeAsync(SprintStatus.Idle);
            using var client = api.CreateClient(api.Tokens.For(api.Owner));

            using var response = await client.PostAsJsonAsync($"api/Sprints/{fixture.SprintId}/complete",
                new { fixture.BoardId, fixture.SprintId, MoveToBacklog = true }, TestContext.Current.CancellationToken);

            await ResponseBodies.ShouldBeRefusalAsync(response, HttpStatusCode.Conflict, ResultCode.Conflict,
                SprintLifecycleMessages.OnlyActiveCompletes);
            (await SprintAsync(api, fixture.SprintId)).ShouldNotBeNull().Status.ShouldBe(SprintStatus.Idle);
        }

        [Fact]
        [Trait("Requirement", "NFR-602")]
        [Trait("Requirement", "FR-618")]
        public async Task Edit_CompletedSprintDates_Returns409()
        {
            var (api, fixture) = await ArrangeAsync(SprintStatus.Completed);
            using var client = api.CreateClient(api.Tokens.For(api.Owner));

            using var response = await client.PostAsJsonAsync($"api/Board/{fixture.BoardId}/sprints",
                new { fixture.BoardId, fixture.SprintId, Name = "Renamed", Goal = "Goal", StartDate = Start, EndDate = End.AddDays(7) },
                TestContext.Current.CancellationToken);

            await ResponseBodies.ShouldBeRefusalAsync(response, HttpStatusCode.Conflict, ResultCode.Conflict,
                SprintLifecycleMessages.CompletedKeepsDates);
            var stored = (await SprintAsync(api, fixture.SprintId)).ShouldNotBeNull();
            stored.EndDate.ShouldBe(End);
            stored.Name.ShouldNotBe("Renamed");
        }

        [Fact]
        [Trait("Requirement", "NFR-602")]
        [Trait("Requirement", "FR-622")]
        public async Task Edit_ActiveSprintEmptiedEndDate_Returns409()
        {
            var (api, fixture) = await ArrangeAsync(SprintStatus.Active);
            using var client = api.CreateClient(api.Tokens.For(api.Owner));

            using var response = await client.PostAsJsonAsync($"api/Board/{fixture.BoardId}/sprints",
                new { fixture.BoardId, fixture.SprintId, Name = "Renamed", Goal = "Goal", StartDate = Start, EndDate = (DateTime?)null },
                TestContext.Current.CancellationToken);

            await ResponseBodies.ShouldBeRefusalAsync(response, HttpStatusCode.Conflict, ResultCode.Conflict,
                SprintLifecycleMessages.RunningKeepsDates);
            var stored = (await SprintAsync(api, fixture.SprintId)).ShouldNotBeNull();
            stored.EndDate.ShouldBe(End);
            stored.Name.ShouldNotBe("Renamed");
        }

        [Fact]
        [Trait("Requirement", "FR-619")]
        public async Task Edit_CompletedSprintWithoutDates_RenamesWithEmptyDates()
        {
            var (api, fixture) = await ArrangeAsync(SprintStatus.Completed, withDates: false);
            using var client = api.CreateClient(api.Tokens.For(api.Owner));

            using var response = await client.PostAsJsonAsync($"api/Board/{fixture.BoardId}/sprints",
                new { fixture.BoardId, fixture.SprintId, Name = "Renamed", Goal = "Goal", StartDate = (DateTime?)null, EndDate = (DateTime?)null },
                TestContext.Current.CancellationToken);

            var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, text);
            JsonNode.Parse(text).ShouldNotBeNull()["succeeded"]!.GetValue<bool>().ShouldBeTrue(text);
            var stored = (await SprintAsync(api, fixture.SprintId)).ShouldNotBeNull();
            stored.Name.ShouldBe("Renamed");
            stored.StartDate.ShouldBeNull();
            stored.EndDate.ShouldBeNull();
        }

        [Fact]
        [Trait("Requirement", "FR-634")]
        public async Task EditIdleSprint_ClearsBothDates_WhileCreateStillRequiresThem()
        {
            var (api, fixture) = await ArrangeAsync(SprintStatus.Idle);
            using var client = api.CreateClient(api.Tokens.For(api.Owner));

            using var create = await client.PostAsJsonAsync($"api/Board/{fixture.BoardId}/sprints",
                new { fixture.BoardId, Name = "New", Goal = "Goal", StartDate = (DateTime?)null, EndDate = (DateTime?)null },
                TestContext.Current.CancellationToken);
            using var edit = await client.PostAsJsonAsync($"api/Board/{fixture.BoardId}/sprints",
                new { fixture.BoardId, fixture.SprintId, Name = "Renamed", Goal = "Goal", StartDate = (DateTime?)null, EndDate = (DateTime?)null },
                TestContext.Current.CancellationToken);

            create.StatusCode.ShouldBe(HttpStatusCode.BadRequest, "create is unchanged: both dates are required");
            (await SprintCountAsync(api, fixture.BoardId)).ShouldBe(1, "no sprint is created");
            var text = await edit.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            edit.StatusCode.ShouldBe(HttpStatusCode.OK, text);
            var stored = (await SprintAsync(api, fixture.SprintId)).ShouldNotBeNull();
            stored.Name.ShouldBe("Renamed");
            stored.StartDate.ShouldBeNull();
            stored.EndDate.ShouldBeNull();
        }

        [Fact]
        [Trait("Requirement", "FR-631")]
        public async Task GetCards_OnePerPage_TotalCountIsAllMatchingIssues()
        {
            var (api, fixture) = await ArrangeAsync(SprintStatus.Idle);
            using (var scope = api.Services.CreateScope())
            {
                var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
                var cards = await context.Cards
                    .Where(card => card.Id == fixture.CardId || card.Id == fixture.Card2Id)
                    .ToListAsync(TestContext.Current.CancellationToken);
                cards.ForEach(card => card.SprintId = fixture.SprintId);
                await context.SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            using var client = api.CreateClient(api.Tokens.For(api.Owner));

            using var response = await client.GetAsync(
                $"api/Sprints/{fixture.SprintId}/cards?pageNumber=1&pageSize=1&status={CardStatus.Active}",
                TestContext.Current.CancellationToken);

            var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, text);
            var body = JsonNode.Parse(text).ShouldNotBeNull();
            body["data"]!.AsArray().Count.ShouldBe(1, text);
            body["totalCount"]!.GetValue<int>().ShouldBe(2, text);
        }

        [Fact]
        [Trait("Requirement", "NFR-602")]
        [Trait("Requirement", "FR-625")]
        public async Task Delete_ActiveSprint_Returns409()
        {
            var (api, fixture) = await ArrangeAsync(SprintStatus.Active);
            using var client = api.CreateClient(api.Tokens.For(api.Owner));

            using var response = await client.DeleteAsync($"api/Sprints/{fixture.SprintId}", TestContext.Current.CancellationToken);

            await ResponseBodies.ShouldBeRefusalAsync(response, HttpStatusCode.Conflict, ResultCode.Conflict,
                SprintLifecycleMessages.OnlyIdleDeletes);
            (await SprintAsync(api, fixture.SprintId)).ShouldNotBeNull().Status.ShouldBe(SprintStatus.Active);
        }

        [Fact]
        [Trait("Requirement", "NFR-602")]
        [Trait("Requirement", "FR-633")]
        public async Task Complete_TwoDestinations_Returns200NotSucceeded()
        {
            var (api, fixture) = await ArrangeAsync(SprintStatus.Active);
            using var client = api.CreateClient(api.Tokens.For(api.Owner));

            using var response = await client.PostAsJsonAsync($"api/Sprints/{fixture.SprintId}/complete",
                new
                {
                    fixture.BoardId,
                    fixture.SprintId,
                    MoveToBacklog = true,
                    CreateNewSprint = true,
                    NewSprintStartDate = End,
                    NewSprintEndDate = End.AddDays(14),
                },
                TestContext.Current.CancellationToken);

            await ResponseBodies.ShouldBeRefusalAsync(response, HttpStatusCode.OK, ResultCode.Ok,
                SprintLifecycleMessages.OneDestination);
            (await SprintAsync(api, fixture.SprintId)).ShouldNotBeNull().Status.ShouldBe(SprintStatus.Active);
            (await SprintCountAsync(api, fixture.BoardId)).ShouldBe(1, "no new sprint is created");
        }

        [Fact]
        [Trait("Requirement", "FR-624")]
        public async Task Delete_IdleSprint_Returns200AndDeletes()
        {
            var (api, fixture) = await ArrangeAsync(SprintStatus.Idle);
            using var client = api.CreateClient(api.Tokens.For(api.Owner));

            using var response = await client.DeleteAsync($"api/Sprints/{fixture.SprintId}", TestContext.Current.CancellationToken);

            var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, text);
            var body = JsonNode.Parse(text).ShouldNotBeNull();
            body["succeeded"]!.GetValue<bool>().ShouldBeTrue(text);
            body["messages"]!.AsArray().Select(item => item!.GetValue<string>()).ShouldBe([SprintLifecycleMessages.Deleted], text);
            (await SprintAsync(api, fixture.SprintId)).ShouldBeNull();
        }

        /// <summary>A new fixture whose sprint has the given status, and both dates or none.</summary>
        private async Task<(ApiTestHost Api, Fixture Fixture)> ArrangeAsync(SprintStatus status, bool withDates = true)
        {
            var api = await host.GetAsync();
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            using (var scope = api.Services.CreateScope())
            {
                var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
                var sprint = await context.Sprints.SingleAsync(sprint => sprint.Id == fixture.SprintId, TestContext.Current.CancellationToken);
                sprint.Status = status;
                sprint.StartDate = withDates ? Start : null;
                sprint.EndDate = withDates ? End : null;
                sprint.DateCompleted = status == SprintStatus.Completed ? End : null;
                await context.SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            return (api, fixture);
        }

        private static async Task<Sprint?> SprintAsync(ApiTestHost api, Guid sprintId)
        {
            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            return await context.Sprints.AsNoTracking()
                .SingleOrDefaultAsync(sprint => sprint.Id == sprintId, TestContext.Current.CancellationToken);
        }

        private static async Task<int> SprintCountAsync(ApiTestHost api, Guid boardId)
        {
            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            return await context.Sprints.CountAsync(sprint => sprint.BoardId == boardId, TestContext.Current.CancellationToken);
        }
    }
}
