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

        /// <summary>A new fixture whose sprint has the given status and both dates.</summary>
        private async Task<(ApiTestHost Api, Fixture Fixture)> ArrangeAsync(SprintStatus status)
        {
            var api = await host.GetAsync();
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            using (var scope = api.Services.CreateScope())
            {
                var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
                var sprint = await context.Sprints.SingleAsync(sprint => sprint.Id == fixture.SprintId, TestContext.Current.CancellationToken);
                sprint.Status = status;
                sprint.StartDate = Start;
                sprint.EndDate = End;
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
