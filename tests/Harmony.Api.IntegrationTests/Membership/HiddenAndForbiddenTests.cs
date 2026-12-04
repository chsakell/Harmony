using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Harmony.Api.Filters;
using Harmony.Api.IntegrationTests.Harness;
using Harmony.Application.Constants;
using Harmony.Domain.Enums;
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
        [Trait("Requirement", "NFR-408")]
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

        [Fact]
        [Trait("Requirement", "FR-202")]
        public async Task UpdateTitle_NonMemberPrivateCard_Returns404AndTitleUnchanged()
        {
            var api = await host.GetAsync();
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            var titleBefore = await CardTitleAsync(api, fixture.CardId);
            using var client = api.CreateClient(api.Tokens.For(api.NonMember));

            using var response = await client.PutAsJsonAsync($"api/Cards/{fixture.CardId}/title",
                new { CardId = fixture.CardId, Title = "Changed by an outsider", BoardId = fixture.BoardId }, TestContext.Current.CancellationToken);

            await ResponseBodies.ShouldBeNotFoundAsync(response);
            (await CardTitleAsync(api, fixture.CardId)).ShouldBe(titleBefore);
        }

        [Fact]
        [Trait("Requirement", "FR-203")]
        [Trait("Requirement", "NFR-205")]
        public async Task UpdateTitle_OwnerRandomCard_Returns404NotFoundBody()
        {
            var api = await host.GetAsync();
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            var randomCardId = Guid.NewGuid();
            using var client = api.CreateClient(api.Tokens.For(api.Owner));

            using var response = await client.PutAsJsonAsync($"api/Cards/{randomCardId}/title",
                new { CardId = randomCardId, Title = "Nothing", BoardId = fixture.BoardId }, TestContext.Current.CancellationToken);

            await ResponseBodies.ShouldBeNotFoundAsync(response);
        }

        /// <summary>A board role comes before workspace membership: a workspace member made Observer only reads (FR-205).</summary>
        [Fact]
        [Trait("Requirement", "FR-205")]
        public async Task WorkspaceBoard_ExplicitObserverRole_Returns403OnTitle()
        {
            var api = await host.GetAsync();
            var observer = await TestUsers.CreateAsync(api.Services, "observer");
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner, new FixtureOptions(Visibility: BoardVisibility.Workspace,
                BoardMembers: [(observer.Id, UserBoardAccess.Observer)], WorkspaceMembers: [observer.Id]));
            var titleBefore = await CardTitleAsync(api, fixture.CardId);
            using var client = api.CreateClient(api.Tokens.For(observer));

            using var response = await client.PutAsJsonAsync($"api/Cards/{fixture.CardId}/title",
                new { CardId = fixture.CardId, Title = "Changed by an Observer", BoardId = fixture.BoardId }, TestContext.Current.CancellationToken);

            await ResponseBodies.ShouldBeForbiddenAsync(response);
            (await CardTitleAsync(api, fixture.CardId)).ShouldBe(titleBefore);
        }

        /// <summary>On a Public board of their own workspace, a workspace member is a Member, not a public reader (FR-205).</summary>
        [Fact]
        [Trait("Requirement", "FR-205")]
        public async Task PublicBoardInOwnWorkspace_Insider_ChangesTitle()
        {
            var api = await host.GetAsync();
            var insider = await TestUsers.CreateAsync(api.Services, "insider");
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner,
                new FixtureOptions(Visibility: BoardVisibility.Public, WorkspaceMembers: [insider.Id]));
            using var client = api.CreateClient(api.Tokens.For(insider));

            using var response = await client.PutAsJsonAsync($"api/Cards/{fixture.CardId}/title",
                new { CardId = fixture.CardId, Title = "Changed by an insider", BoardId = fixture.BoardId }, TestContext.Current.CancellationToken);

            var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, text);
            (await CardTitleAsync(api, fixture.CardId)).ShouldBe("Changed by an insider");
        }

        [Fact]
        [Trait("Requirement", "FR-216")]
        public async Task TrustedHeader_NonMember_Returns404()
        {
            var api = await host.GetAsync();
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            using var client = api.CreateClient(api.Tokens.For(api.NonMember));
            client.DefaultRequestHeaders.Add(ServiceConstants.TrustedClientHeader, ServiceConstants.HarmonyAutomations);
            var ct = TestContext.Current.CancellationToken;

            using var addMember = await client.PostAsJsonAsync($"api/Cards/{fixture.CardId}/members",
                new { CardId = fixture.CardId, UserId = api.NonMember.Id, BoardId = fixture.BoardId }, ct);
            using var deleteLink = await client.DeleteAsync($"api/Links/{fixture.LinkId}?boardId={fixture.BoardId}", ct);

            await ResponseBodies.ShouldBeNotFoundAsync(addMember);
            await ResponseBodies.ShouldBeNotFoundAsync(deleteLink);
            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            (await context.UserCards.AnyAsync(member => member.CardId == fixture.CardId && member.UserId == api.NonMember.Id, ct)).ShouldBeFalse();
            (await context.UserBoards.AnyAsync(member => member.BoardId == fixture.BoardId && member.UserId == api.NonMember.Id, ct)).ShouldBeFalse();
            (await context.Links.AnyAsync(link => link.Id == fixture.LinkId, ct)).ShouldBeTrue();
        }

        private static async Task<string> CardTitleAsync(ApiTestHost api, Guid cardId)
        {
            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            return await context.Cards.IgnoreQueryFilters().Where(card => card.Id == cardId).Select(card => card.Title)
                .SingleAsync(TestContext.Current.CancellationToken);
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
