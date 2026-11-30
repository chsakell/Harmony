using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Harmony.Api.Filters;
using Harmony.Api.IntegrationTests.Harness;
using Harmony.Persistence.DbContext;
using Harmony.Shared.Wrapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Shouldly;
using Xunit;

namespace Harmony.Api.IntegrationTests.Membership
{
    /// <summary>
    /// People outside a workspace or board get nothing, even when they know the IDs (spec #27, US1): hidden is 404 with
    /// the not-found body (NFR-205), and each refusal is logged once (NFR-206).
    /// </summary>
    public class HiddenAndForbiddenTests(ApiTestHost host)
    {
        [Fact]
        [Trait("Requirement", "FR-201")]
        public async Task WorkspaceMembers_NonMember_Returns404()
        {
            var api = await host.GetAsync();
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            using var client = api.CreateClient(api.Tokens.For(api.NonMember));

            using var response = await client.GetAsync($"api/Workspace/{fixture.WorkspaceId}/members", TestContext.Current.CancellationToken);

            await ResponseBodies.ShouldBeNotFoundAsync(response);
        }

        [Fact]
        [Trait("Requirement", "FR-201")]
        public async Task AddWorkspaceMember_NonMemberAddsSelf_Returns404AndMembersUnchanged()
        {
            var api = await host.GetAsync();
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            using var client = api.CreateClient(api.Tokens.For(api.NonMember));

            using var response = await client.PostAsJsonAsync($"api/Workspace/{fixture.WorkspaceId}/members/add",
                new { UserId = api.NonMember.Id, WorkspaceId = fixture.WorkspaceId }, TestContext.Current.CancellationToken);

            await ResponseBodies.ShouldBeNotFoundAsync(response);
            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            (await context.UserWorkspaces.Where(member => member.WorkspaceId == fixture.WorkspaceId).Select(member => member.UserId)
                .ToListAsync(TestContext.Current.CancellationToken)).ShouldBe([fixture.OwnerId]);
        }

        [Theory]
        [Trait("Requirement", "FR-203")]
        [Trait("Requirement", "NFR-205")]
        [InlineData("GET", "api/Workspace/{0}")]
        [InlineData("GET", "api/Workspace/{0}/info")]
        [InlineData("GET", "api/Workspace/{0}/boards")]
        [InlineData("GET", "api/Workspace/{0}/members")]
        [InlineData("GET", "api/Workspace/{0}/members/search?term=a")]
        public async Task WorkspaceRequests_RandomId_Returns404WithNotFoundBody(string method, string route)
        {
            var api = await host.GetAsync();
            using var client = api.CreateClient(api.Tokens.For(api.Owner));

            using var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), string.Format(route, Guid.NewGuid())),
                TestContext.Current.CancellationToken);

            await ResponseBodies.ShouldBeNotFoundAsync(response);
        }

        [Fact]
        [Trait("Requirement", "NFR-206")]
        public async Task Refusal_Logged_OnceAtInformationWithoutPersonalData()
        {
            var api = await host.GetAsync();
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            using var client = api.CreateClient(api.Tokens.For(api.NonMember));
            var workspaceId = fixture.WorkspaceId.ToString();

            using var response = await client.GetAsync($"api/Workspace/{workspaceId}/members", TestContext.Current.CancellationToken);

            response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
            var entry = api.Logs.Entries
                .Where(entry => entry.Category == typeof(AccessRefusalFilter).FullName && entry.Message.Contains(workspaceId, StringComparison.Ordinal))
                .ShouldHaveSingleItem();
            entry.Level.ShouldBe(LogLevel.Information);
            entry.Message.ShouldContain(api.NonMember.Id);
            entry.Message.ShouldContain("GetWorkspaceUsersQuery");
            entry.Message.ShouldContain("Workspace");
            entry.Message.ShouldContain("WorkspaceMember");
            entry.Message.ShouldContain("404");
            entry.Message.ShouldNotContain(api.NonMember.Email);
            entry.Message.ShouldNotContain(api.NonMember.UserName);
            entry.Message.ShouldNotContain(api.NonMember.FirstName);
            entry.Message.ShouldNotContain(api.NonMember.LastName);
        }
    }

    /// <summary>The refusal bodies of spec #27 NFR-205.</summary>
    public static class ResponseBodies
    {
        public const string NotFound = "The requested item was not found.";

        public const string Forbidden = "You are not authorized to access this resource.";

        public static Task ShouldBeNotFoundAsync(HttpResponseMessage response) =>
            ShouldBeRefusalAsync(response, HttpStatusCode.NotFound, ResultCode.NotFound, NotFound);

        public static Task ShouldBeForbiddenAsync(HttpResponseMessage response, string message = Forbidden) =>
            ShouldBeRefusalAsync(response, HttpStatusCode.Forbidden, ResultCode.UnauthorisedAccess, message);

        public static async Task ShouldBeRefusalAsync(HttpResponseMessage response, HttpStatusCode status, ResultCode code, string message)
        {
            var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            response.StatusCode.ShouldBe(status, text);
            var body = JsonNode.Parse(text).ShouldNotBeNull();
            body["succeeded"]!.GetValue<bool>().ShouldBeFalse(text);
            body["code"]!.GetValue<int>().ShouldBe((int)code, text);
            body["messages"]!.AsArray().Select(item => item!.GetValue<string>()).ShouldBe([message], text);
        }
    }
}
