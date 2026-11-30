using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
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
    /// A retrospective board has no members of its own: who can open it, and in which role, comes from its parent
    /// board (spec #27, FR-209), and the client offers no member controls on it. So member changes on a retrospective
    /// board are refused and store nothing, and its member list is the parent's (#30).
    /// </summary>
    public class RetrospectiveMembersTests(ApiTestHost host)
    {
        public const string ManagedOnParent = "Members of a retrospective board are managed on its parent board.";

        [Fact]
        [Trait("Bug", "30")]
        public async Task AddCardMember_RetrospectiveCard_Returns403AndStoresNothing()
        {
            var api = await host.GetAsync();
            var colleague = await TestUsers.CreateAsync(api.Services, "colleague");
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner,
                new FixtureOptions(RetrospectiveBoard: true, WorkspaceMembers: [colleague.Id]));
            var retrospectiveBoardId = fixture.RetrospectiveBoardId.ShouldNotBeNull();
            var cardId = await AddRetrospectiveCardAsync(api, retrospectiveBoardId);
            using var client = api.CreateClient(api.Tokens.For(api.Owner));

            using var response = await client.PostAsJsonAsync($"api/Cards/{cardId}/members",
                new { CardId = cardId, UserId = colleague.Id, BoardId = retrospectiveBoardId }, TestContext.Current.CancellationToken);

            await ResponseBodies.ShouldBeForbiddenAsync(response, ManagedOnParent);
            (await IsCardMemberAsync(api, cardId, colleague.Id)).ShouldBeFalse();
            (await BoardMembersTests.BoardRoleAsync(api, retrospectiveBoardId, colleague.Id)).ShouldBeNull();
            (await BoardMembersTests.BoardRoleAsync(api, fixture.BoardId, colleague.Id)).ShouldBeNull();
            PublishedNaming(api, cardId, retrospectiveBoardId).ShouldBeEmpty();
        }

        [Theory]
        [Trait("Bug", "30")]
        [InlineData("add")]
        [InlineData("status")]
        [InlineData("remove")]
        public async Task BoardMemberChange_RetrospectiveBoard_Returns403AndStoresNothing(string change)
        {
            var api = await host.GetAsync();
            var colleague = await TestUsers.CreateAsync(api.Services, "colleague");
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner,
                new FixtureOptions(RetrospectiveBoard: true, WorkspaceMembers: [colleague.Id]));
            var retrospectiveBoardId = fixture.RetrospectiveBoardId.ShouldNotBeNull();
            var ct = TestContext.Current.CancellationToken;

            // A row on the retrospective board, as the defect wrote them, so that a role change or removal has a target.
            UserBoardAccess? expected = null;
            if (change != "add")
            {
                await AddUserBoardAsync(api, retrospectiveBoardId, colleague.Id, UserBoardAccess.Observer);
                expected = UserBoardAccess.Observer;
            }

            using var client = api.CreateClient(api.Tokens.For(api.Owner));
            var route = $"api/Board/{retrospectiveBoardId}/members";
            using var response = change switch
            {
                "add" => await client.PostAsJsonAsync(route,
                    new { BoardId = retrospectiveBoardId, UserId = colleague.Id, Access = UserBoardAccess.Member }, ct),
                "status" => await client.PutAsJsonAsync($"{route}/{colleague.Id}/status",
                    new { BoardId = retrospectiveBoardId, UserId = colleague.Id, Access = UserBoardAccess.Member }, ct),
                _ => await client.DeleteAsync($"{route}/{colleague.Id}", ct),
            };

            await ResponseBodies.ShouldBeForbiddenAsync(response, ManagedOnParent);
            (await BoardMembersTests.BoardRoleAsync(api, retrospectiveBoardId, colleague.Id)).ShouldBe(expected);
            (await BoardMembersTests.BoardRoleAsync(api, fixture.BoardId, colleague.Id)).ShouldBeNull();
            PublishedNaming(api, retrospectiveBoardId).ShouldBeEmpty();
        }

        [Fact]
        [Trait("Bug", "30")]
        public async Task Members_RetrospectiveBoard_AreTheParentBoardsMembers()
        {
            var api = await host.GetAsync();
            var member = await TestUsers.CreateAsync(api.Services, "member");
            var stray = await TestUsers.CreateAsync(api.Services, "stray");
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner, new FixtureOptions(RetrospectiveBoard: true,
                BoardMembers: [(member.Id, UserBoardAccess.Member)], WorkspaceMembers: [member.Id, stray.Id]));
            var retrospectiveBoardId = fixture.RetrospectiveBoardId.ShouldNotBeNull();
            await AddUserBoardAsync(api, retrospectiveBoardId, stray.Id, UserBoardAccess.Member);
            using var client = api.CreateClient(api.Tokens.For(api.Owner));

            using var response = await client.GetAsync($"api/Board/{retrospectiveBoardId}/members", TestContext.Current.CancellationToken);

            await BoardMembersTests.ShouldSucceedAsync(response);
            var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            var members = JsonNode.Parse(text)!["data"]!.AsArray()
                .Select(item => (Id: item!["id"]!.GetValue<string>(), Access: (UserBoardAccess)item["access"]!.GetValue<int>()))
                .OrderBy(item => item.Id)
                .ToList();
            members.ShouldBe(new[] { (api.Owner.Id, UserBoardAccess.Admin), (member.Id, UserBoardAccess.Member) }.OrderBy(item => item.Item1).ToList(), text);
        }

        [Fact]
        [Trait("Bug", "30")]
        public async Task SearchMembers_RetrospectiveBoard_MarksTheParentBoardsMembers()
        {
            var api = await host.GetAsync();
            var member = await TestUsers.CreateAsync(api.Services, "member");
            var stray = await TestUsers.CreateAsync(api.Services, "stray");
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner, new FixtureOptions(RetrospectiveBoard: true,
                BoardMembers: [(member.Id, UserBoardAccess.Member)], WorkspaceMembers: [member.Id, stray.Id]));
            var retrospectiveBoardId = fixture.RetrospectiveBoardId.ShouldNotBeNull();
            await AddUserBoardAsync(api, retrospectiveBoardId, stray.Id, UserBoardAccess.Member);
            using var client = api.CreateClient(api.Tokens.For(api.Owner));

            var found = await SearchAsync(client, retrospectiveBoardId, member.UserName);
            var strayFound = await SearchAsync(client, retrospectiveBoardId, stray.UserName);

            found.ShouldBe((true, (UserBoardAccess?)UserBoardAccess.Member));
            strayFound.ShouldBe((false, (UserBoardAccess?)null));
        }

        /// <summary>
        /// An Admin row on a retrospective board, as the defect wrote them, can no longer be changed through the API, so it
        /// must not block removing that member from the workspace (FR-234); the cascade (FR-233) deletes it.
        /// </summary>
        [Fact]
        [Trait("Bug", "30")]
        public async Task RemoveWorkspaceMember_OnlyAdminRowOnRetrospectiveBoard_RemovesMemberAndRow()
        {
            var api = await host.GetAsync();
            var leaving = await TestUsers.CreateAsync(api.Services, "leaving");
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner,
                new FixtureOptions(RetrospectiveBoard: true, WorkspaceMembers: [leaving.Id]));
            var retrospectiveBoardId = fixture.RetrospectiveBoardId.ShouldNotBeNull();
            await AddUserBoardAsync(api, retrospectiveBoardId, leaving.Id, UserBoardAccess.Admin);
            using var client = api.CreateClient(api.Tokens.For(api.Owner));

            using var response = await client.PostAsJsonAsync($"api/Workspace/{fixture.WorkspaceId}/members/remove",
                new { WorkspaceId = fixture.WorkspaceId, UserId = leaving.Id }, TestContext.Current.CancellationToken);

            await BoardMembersTests.ShouldSucceedAsync(response);
            (await BoardMembersTests.IsWorkspaceMemberAsync(api, fixture.WorkspaceId, leaving.Id)).ShouldBeFalse();
            (await BoardMembersTests.BoardRoleAsync(api, retrospectiveBoardId, leaving.Id)).ShouldBeNull();
        }

        /// <summary>A list, an issue type and a card on the retrospective board, as the retrospective page creates them.</summary>
        private static async Task<Guid> AddRetrospectiveCardAsync(ApiTestHost api, Guid retrospectiveBoardId)
        {
            var list = new BoardList { Id = Guid.NewGuid(), Title = "Went well", BoardId = retrospectiveBoardId, UserId = api.Owner.Id, Status = BoardListStatus.Active };
            var issueType = new IssueType { Id = Guid.NewGuid(), Summary = "Retrospective item", Description = "Retrospective item", BoardId = retrospectiveBoardId };
            var card = new Card
            {
                Id = Guid.NewGuid(),
                Title = $"Retrospective card {Guid.NewGuid():N}",
                UserId = api.Owner.Id,
                BoardListId = list.Id,
                IssueTypeId = issueType.Id,
                Status = CardStatus.Active,
                Position = 0,
                SerialNumber = 1,
            };

            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            context.AddRange(list, issueType, card);
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
            return card.Id;
        }

        /// <summary>The single search result for a unique user name: whether it is a member, and its role (null for a non-member).</summary>
        private static async Task<(bool IsMember, UserBoardAccess? Access)> SearchAsync(HttpClient client, Guid boardId, string userName)
        {
            using var response = await client.GetAsync($"api/Board/{boardId}/members/search?term={Uri.EscapeDataString(userName)}",
                TestContext.Current.CancellationToken);
            await BoardMembersTests.ShouldSucceedAsync(response);
            var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            var item = JsonNode.Parse(text)!["data"]!.AsArray().ShouldHaveSingleItem(text)!;
            return (item["isMember"]!.GetValue<bool>(), (UserBoardAccess?)item["access"]?.GetValue<int>());
        }

        private static async Task AddUserBoardAsync(ApiTestHost api, Guid boardId, string userId, UserBoardAccess access)
        {
            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            context.Add(new UserBoard { BoardId = boardId, UserId = userId, Access = access });
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        private static async Task<bool> IsCardMemberAsync(ApiTestHost api, Guid cardId, string userId)
        {
            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            return await context.UserCards.AnyAsync(member => member.CardId == cardId && member.UserId == userId, TestContext.Current.CancellationToken);
        }

        /// <summary>The publisher's messages whose payload names any of the given IDs.</summary>
        private static List<PublishedMessage> PublishedNaming(ApiTestHost api, params Guid[] ids) =>
            api.Publisher.Published
                .Where(message => JsonSerializer.Serialize(message.Payload) is var payload
                    && ids.Any(id => payload.Contains(id.ToString(), StringComparison.OrdinalIgnoreCase)))
                .ToList();
    }
}
