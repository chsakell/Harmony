using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Harmony.Api.IntegrationTests.Harness;
using Harmony.Domain.Enums;
using Shouldly;
using Xunit;

namespace Harmony.Api.IntegrationTests.Membership
{
    /// <summary>
    /// Membership and role changes apply to the very next request (spec #27, FR-240 to FR-242), and the member lists
    /// show them on their next read (FR-243). Access answers are not remembered between requests.
    /// </summary>
    public class AccessChangeTests(ApiTestHost host)
    {
        [Fact]
        [Trait("Requirement", "FR-243")]
        public async Task MembersLists_AfterAddAndRoleChange_ShowBothOnNextRead()
        {
            var api = await host.GetAsync();
            var colleague = await TestUsers.CreateAsync(api.Services, "colleague");
            var member = await TestUsers.CreateAsync(api.Services, "member");
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner, new FixtureOptions(
                BoardMembers: [(member.Id, UserBoardAccess.Member)], WorkspaceMembers: [colleague.Id, member.Id]));
            using var client = api.CreateClient(api.Tokens.For(api.Owner));
            var ct = TestContext.Current.CancellationToken;

            (await BoardMembersAsync(client, fixture)).ShouldNotContainKey(colleague.Id);
            (await CardMembersAsync(client, fixture)).ShouldNotContain(colleague.Id);

            using var add = await client.PostAsJsonAsync($"api/Board/{fixture.BoardId}/members",
                new { BoardId = fixture.BoardId, UserId = colleague.Id, Access = UserBoardAccess.Observer }, ct);
            await BoardMembersTests.ShouldSucceedAsync(add);
            using var role = await client.PutAsJsonAsync($"api/Board/{fixture.BoardId}/members/{member.Id}/status",
                new { BoardId = fixture.BoardId, UserId = member.Id, Access = UserBoardAccess.Admin }, ct);
            await BoardMembersTests.ShouldSucceedAsync(role);

            var boardMembers = await BoardMembersAsync(client, fixture);
            boardMembers.ShouldContainKeyAndValue(colleague.Id, (int)UserBoardAccess.Observer);
            boardMembers.ShouldContainKeyAndValue(member.Id, (int)UserBoardAccess.Admin);
            (await CardMembersAsync(client, fixture)).ShouldContain(colleague.Id);
        }

        [Fact]
        [Trait("Requirement", "FR-240")]
        public async Task RemovedBoardMember_NextLoad_Returns404()
        {
            var api = await host.GetAsync();
            var member = await TestUsers.CreateAsync(api.Services, "member");
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner,
                new FixtureOptions(BoardMembers: [(member.Id, UserBoardAccess.Member)], WorkspaceMembers: [member.Id]));
            using var memberClient = api.CreateClient(api.Tokens.For(member));
            using var ownerClient = api.CreateClient(api.Tokens.For(api.Owner));
            var ct = TestContext.Current.CancellationToken;

            using (var first = await LoadAsync(memberClient, fixture))
            {
                first.StatusCode.ShouldBe(HttpStatusCode.OK, await first.Content.ReadAsStringAsync(ct));
            }

            using var remove = await ownerClient.DeleteAsync($"api/Board/{fixture.BoardId}/members/{member.Id}", ct);
            await BoardMembersTests.ShouldSucceedAsync(remove);

            using var next = await LoadAsync(memberClient, fixture);
            await ResponseBodies.ShouldBeNotFoundAsync(next);
        }

        [Fact]
        [Trait("Requirement", "FR-240")]
        [Trait("Requirement", "FR-205")]
        public async Task RemovedFromWorkspaceBoardButStillWorkspaceMember_NextChange_IsLetIn()
        {
            var api = await host.GetAsync();
            var member = await TestUsers.CreateAsync(api.Services, "member");
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner, new FixtureOptions(Visibility: BoardVisibility.Workspace,
                BoardMembers: [(member.Id, UserBoardAccess.Member)], WorkspaceMembers: [member.Id]));
            using var memberClient = api.CreateClient(api.Tokens.For(member));
            using var ownerClient = api.CreateClient(api.Tokens.For(api.Owner));
            var ct = TestContext.Current.CancellationToken;

            using var remove = await ownerClient.DeleteAsync($"api/Board/{fixture.BoardId}/members/{member.Id}", ct);
            await BoardMembersTests.ShouldSucceedAsync(remove);

            using var next = await RenameCardAsync(memberClient, fixture, "Still a Member through the workspace");
            await BoardMembersTests.ShouldSucceedAsync(next);
        }

        [Fact]
        [Trait("Requirement", "FR-241")]
        public async Task MadeObserver_NextChange_Returns403()
        {
            var api = await host.GetAsync();
            var member = await TestUsers.CreateAsync(api.Services, "member");
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner,
                new FixtureOptions(BoardMembers: [(member.Id, UserBoardAccess.Member)], WorkspaceMembers: [member.Id]));
            using var memberClient = api.CreateClient(api.Tokens.For(member));
            using var ownerClient = api.CreateClient(api.Tokens.For(api.Owner));
            var ct = TestContext.Current.CancellationToken;

            using (var first = await RenameCardAsync(memberClient, fixture, "Changed by a Member"))
            {
                await BoardMembersTests.ShouldSucceedAsync(first);
            }

            using var demote = await ownerClient.PutAsJsonAsync($"api/Board/{fixture.BoardId}/members/{member.Id}/status",
                new { BoardId = fixture.BoardId, UserId = member.Id, Access = UserBoardAccess.Observer }, ct);
            await BoardMembersTests.ShouldSucceedAsync(demote);

            using var next = await RenameCardAsync(memberClient, fixture, "Changed by an Observer");
            await ResponseBodies.ShouldBeForbiddenAsync(next);
        }

        [Fact]
        [Trait("Requirement", "FR-242")]
        public async Task RemovedFromWorkspace_NextLoad_Returns404()
        {
            var api = await host.GetAsync();
            var insider = await TestUsers.CreateAsync(api.Services, "insider");
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner,
                new FixtureOptions(Visibility: BoardVisibility.Workspace, WorkspaceMembers: [insider.Id]));
            using var insiderClient = api.CreateClient(api.Tokens.For(insider));
            using var ownerClient = api.CreateClient(api.Tokens.For(api.Owner));
            var ct = TestContext.Current.CancellationToken;

            using (var first = await LoadAsync(insiderClient, fixture))
            {
                first.StatusCode.ShouldBe(HttpStatusCode.OK, await first.Content.ReadAsStringAsync(ct));
            }

            using var remove = await ownerClient.PostAsJsonAsync($"api/Workspace/{fixture.WorkspaceId}/members/remove",
                new { WorkspaceId = fixture.WorkspaceId, UserId = insider.Id }, ct);
            await BoardMembersTests.ShouldSucceedAsync(remove);

            using var next = await LoadAsync(insiderClient, fixture);
            await ResponseBodies.ShouldBeNotFoundAsync(next);
        }

        private static Task<HttpResponseMessage> LoadAsync(HttpClient client, Fixture fixture) =>
            client.PostAsJsonAsync($"api/Board/{fixture.BoardId}/load", new
            {
                BoardId = fixture.BoardId,
                MaxCardsPerList = 20,
                ListIds = Array.Empty<Guid>(),
                IssueTypeIds = Array.Empty<Guid>(),
                Assignees = Array.Empty<string>(),
            }, TestContext.Current.CancellationToken);

        private static Task<HttpResponseMessage> RenameCardAsync(HttpClient client, Fixture fixture, string title) =>
            client.PutAsJsonAsync($"api/Cards/{fixture.CardId}/title",
                new { CardId = fixture.CardId, Title = title, BoardId = fixture.BoardId }, TestContext.Current.CancellationToken);

        /// <summary><c>GET api/Board/{id}/members</c>: each member's ID and role.</summary>
        private static async Task<Dictionary<string, int>> BoardMembersAsync(HttpClient client, Fixture fixture)
        {
            var data = await DataAsync(client, $"api/Board/{fixture.BoardId}/members");
            return data.ToDictionary(item => item!["id"]!.GetValue<string>(), item => item!["access"]!.GetValue<int>());
        }

        /// <summary><c>GET api/Cards/{id}/members</c>: the IDs of the users it lists.</summary>
        private static async Task<List<string>> CardMembersAsync(HttpClient client, Fixture fixture) =>
            (await DataAsync(client, $"api/Cards/{fixture.CardId}/members")).Select(item => item!["id"]!.GetValue<string>()).ToList();

        private static async Task<JsonArray> DataAsync(HttpClient client, string route)
        {
            using var response = await client.GetAsync(route, TestContext.Current.CancellationToken);
            var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, text);
            return JsonNode.Parse(text)!["data"].ShouldNotBeNull(text).AsArray();
        }
    }
}
