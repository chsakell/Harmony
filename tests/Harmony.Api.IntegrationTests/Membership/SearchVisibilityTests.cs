using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Harmony.Api.IntegrationTests.Harness;
using Harmony.Domain.Entities;
using Harmony.Domain.Enums;
using Harmony.Persistence.DbContext;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace Harmony.Api.IntegrationTests.Membership
{
    /// <summary>
    /// Searches return only cards from boards the caller can see, and a named board the caller cannot see is hidden
    /// (spec #27, FR-210); a workspace's board list shows only the boards the member can see (FR-211).
    /// </summary>
    public class SearchVisibilityTests(ApiTestHost host)
    {
        [Fact]
        [Trait("Requirement", "FR-210")]
        public async Task GlobalSearch_NeedleOnInvisibleBoard_ReturnsOnlyVisible()
        {
            var api = await host.GetAsync();
            var (caller, visibleCard, invisibleCard, needle) = await TwoTeamsWithNeedleAsync(api);
            using var client = api.CreateClient(api.Tokens.For(caller));

            using var response = await client.GetAsync($"api/Search?text={needle}", TestContext.Current.CancellationToken);

            var ids = await DataIdsAsync(response, "cardId");
            ids.ShouldContain(visibleCard.ToString());
            ids.ShouldNotContain(invisibleCard.ToString());
        }

        [Fact]
        [Trait("Requirement", "FR-210")]
        public async Task AdvancedSearch_NoBoard_ReturnsOnlyVisible()
        {
            var api = await host.GetAsync();
            var (caller, visibleCard, invisibleCard, needle) = await TwoTeamsWithNeedleAsync(api);
            using var client = api.CreateClient(api.Tokens.For(caller));

            using var response = await client.PostAsJsonAsync("api/Search/advanced", new { Title = needle, CardStatus = 0 },
                TestContext.Current.CancellationToken);

            var ids = await DataIdsAsync(response, "cardId");
            ids.ShouldContain(visibleCard.ToString());
            ids.ShouldNotContain(invisibleCard.ToString());
        }

        [Fact]
        [Trait("Requirement", "FR-210")]
        public async Task CardsSearch_OwnBoard_ExcludesPrivateBoardsCallerIsNotOn()
        {
            var api = await host.GetAsync();
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            var needle = Needle();
            var visibleCard = await AddBoardWithCardAsync(api, fixture.WorkspaceId, BoardVisibility.Private, $"{needle} mine", api.Owner.Id);
            var stranger = await TestUsers.CreateAsync(api.Services, "private-board");
            var privateCard = await AddBoardWithCardAsync(api, fixture.WorkspaceId, BoardVisibility.Private, $"{needle} theirs", stranger.Id);
            using var client = api.CreateClient(api.Tokens.For(api.Owner));

            using var response = await client.GetAsync(
                $"api/Cards/search?boardId={fixture.BoardId}&pageNumber=1&pageSize=50&searchTerm={needle}", TestContext.Current.CancellationToken);

            var ids = await DataIdsAsync(response, "id");
            ids.ShouldContain(visibleCard.ToString());
            ids.ShouldNotContain(privateCard.ToString());
        }

        [Fact]
        [Trait("Requirement", "FR-210")]
        public async Task AdvancedSearchAndCardsSearch_InvisibleBoard_Returns404()
        {
            var api = await host.GetAsync();
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            using var client = api.CreateClient(api.Tokens.For(api.NonMember));
            var ct = TestContext.Current.CancellationToken;

            using var advanced = await client.PostAsJsonAsync("api/Search/advanced", new { BoardId = fixture.BoardId, CardStatus = 0 }, ct);
            using var cards = await client.GetAsync($"api/Cards/search?boardId={fixture.BoardId}&pageNumber=1&pageSize=10", ct);

            await ResponseBodies.ShouldBeNotFoundAsync(advanced);
            await ResponseBodies.ShouldBeNotFoundAsync(cards);
        }

        [Theory]
        [Trait("Requirement", "FR-211")]
        [InlineData("api/Workspace/{0}/boards")]
        [InlineData("api/Workspace/{0}")]
        public async Task WorkspaceBoards_Insider_ReturnsWorkspaceAndPublicNotPrivate(string route)
        {
            var api = await host.GetAsync();
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            var workspaceBoard = await AddBoardAsync(api, fixture.WorkspaceId, BoardVisibility.Workspace, api.Owner.Id);
            var publicBoard = await AddBoardAsync(api, fixture.WorkspaceId, BoardVisibility.Public, api.Owner.Id);
            var insider = await TestUsers.CreateAsync(api.Services, "insider");
            await AddWorkspaceMemberAsync(api, fixture.WorkspaceId, insider.Id);
            using var client = api.CreateClient(api.Tokens.For(insider));

            using var response = await client.GetAsync(string.Format(route, fixture.WorkspaceId), TestContext.Current.CancellationToken);

            var ids = await DataIdsAsync(response, "id");
            ids.ShouldContain(workspaceBoard.ToString());
            ids.ShouldContain(publicBoard.ToString());
            ids.ShouldNotContain(fixture.BoardId.ToString(), "the fixture board is Private and the insider is not on it");
        }

        /// <summary>
        /// A caller with their own board holding a needle card, and another team's Private board holding one too.
        /// </summary>
        private static async Task<(TestUser Caller, Guid VisibleCard, Guid InvisibleCard, string Needle)> TwoTeamsWithNeedleAsync(ApiTestHost api)
        {
            var caller = await TestUsers.CreateAsync(api.Services, "searcher");
            var callers = await FixtureFactory.CreateAsync(api.Services, caller);
            var theirs = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            var needle = Needle();
            await RenameCardAsync(api, callers.CardId, $"{needle} mine");
            await RenameCardAsync(api, theirs.CardId, $"{needle} theirs");
            return (caller, callers.CardId, theirs.CardId, needle);
        }

        private static string Needle() => $"needle{Guid.NewGuid():N}"[..20];

        private static async Task<List<string>> DataIdsAsync(HttpResponseMessage response, string idProperty)
        {
            var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, text);
            var data = JsonNode.Parse(text)!["data"].ShouldNotBeNull(text).AsArray();
            return data.Select(item => item![idProperty]!.ToString()).ToList();
        }

        private static async Task RenameCardAsync(ApiTestHost api, Guid cardId, string title)
        {
            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            var card = context.Cards.Single(card => card.Id == cardId);
            card.Title = title;
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        private static async Task AddWorkspaceMemberAsync(ApiTestHost api, Guid workspaceId, string userId)
        {
            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            context.UserWorkspaces.Add(new UserWorkspace { WorkspaceId = workspaceId, UserId = userId });
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        private static async Task<Guid> AddBoardAsync(ApiTestHost api, Guid workspaceId, BoardVisibility visibility, string adminId) =>
            (await AddBoardWithCardCoreAsync(api, workspaceId, visibility, cardTitle: null, adminId)).BoardId;

        private static async Task<Guid> AddBoardWithCardAsync(ApiTestHost api, Guid workspaceId, BoardVisibility visibility, string cardTitle,
            string adminId) =>
            (await AddBoardWithCardCoreAsync(api, workspaceId, visibility, cardTitle, adminId)).CardId!.Value;

        /// <summary>A board in the workspace whose only member is <paramref name="adminId"/> (Admin), with a list and an issue type.</summary>
        private static async Task<(Guid BoardId, Guid? CardId)> AddBoardWithCardCoreAsync(ApiTestHost api, Guid workspaceId,
            BoardVisibility visibility, string? cardTitle, string adminId)
        {
            var unique = Guid.NewGuid().ToString("N");
            var board = new Board
            {
                Id = Guid.NewGuid(),
                Title = $"Board {unique}",
                Description = "Search test board",
                UserId = adminId,
                WorkspaceId = workspaceId,
                Visibility = visibility,
                Type = BoardType.Kanban,
                Key = $"S{unique[..5].ToUpperInvariant()}",
            };
            var list = new BoardList { Id = Guid.NewGuid(), Title = "To do", BoardId = board.Id, UserId = adminId, Status = BoardListStatus.Active };
            var issueType = new IssueType { Id = Guid.NewGuid(), Summary = "Task", Description = "Task", BoardId = board.Id };

            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            context.AddRange(board, list, issueType);
            context.UserBoards.Add(new UserBoard { BoardId = board.Id, UserId = adminId, Access = UserBoardAccess.Admin });
            Guid? cardId = null;
            if (cardTitle is not null)
            {
                var card = new Card
                {
                    Id = Guid.NewGuid(),
                    Title = cardTitle,
                    UserId = adminId,
                    BoardListId = list.Id,
                    IssueTypeId = issueType.Id,
                    Status = CardStatus.Active,
                    SerialNumber = 1,
                };
                context.Cards.Add(card);
                cardId = card.Id;
            }

            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
            return (board.Id, cardId);
        }
    }
}
