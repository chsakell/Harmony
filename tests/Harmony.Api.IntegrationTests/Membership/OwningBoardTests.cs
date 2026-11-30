using System.Net;
using System.Net.Http.Json;
using Harmony.Api.IntegrationTests.Harness;
using Harmony.Application.Notifications;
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

        /// <summary>
        /// The Observer of the parent board is an Observer of its retrospective board too, so creating a card there is
        /// forbidden, not hidden (FR-209). The retrospective board gets a list and an issue type, so only the access level
        /// can refuse the request.
        /// </summary>
        [Fact]
        [Trait("Requirement", "FR-209")]
        [Trait("Requirement", "FR-220")]
        public async Task Retrospective_ObserverOnParent_CreateCard_Returns403()
        {
            var api = await host.GetAsync();
            var observer = await TestUsers.CreateAsync(api.Services, "observer");
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner, new FixtureOptions(RetrospectiveBoard: true,
                BoardMembers: [(observer.Id, UserBoardAccess.Observer)], WorkspaceMembers: [observer.Id]));
            var retrospectiveBoardId = fixture.RetrospectiveBoardId.ShouldNotBeNull();
            var list = new BoardList { Id = Guid.NewGuid(), Title = "Went well", BoardId = retrospectiveBoardId, UserId = api.Owner.Id, Status = BoardListStatus.Active };
            var issueType = new IssueType { Id = Guid.NewGuid(), Summary = "Retrospective item", Description = "Retrospective item", BoardId = retrospectiveBoardId };
            var title = $"Observer card {Guid.NewGuid():N}";
            var ct = TestContext.Current.CancellationToken;
            using (var scope = api.Services.CreateScope())
            {
                var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
                context.AddRange(list, issueType);
                await context.SaveChangesAsync(ct);
            }

            using var client = api.CreateClient(api.Tokens.For(observer));
            using var response = await client.PostAsJsonAsync("api/Cards",
                new { Title = title, BoardId = retrospectiveBoardId, ListId = list.Id, IssueType = new { Id = issueType.Id } }, ct);

            await ResponseBodies.ShouldBeForbiddenAsync(response);
            using var check = api.Services.CreateScope();
            (await check.ServiceProvider.GetRequiredService<HarmonyContext>().Cards.IgnoreQueryFilters().AnyAsync(card => card.Title == title, ct))
                .ShouldBeFalse();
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

        [Fact]
        [Trait("Requirement", "FR-207")]
        public async Task CreateBacklog_IssueTypeOfOtherBoard_Returns404AndCreatesNothing()
        {
            var api = await host.GetAsync();
            var own = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            var other = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            var title = $"Backlog {Guid.NewGuid():N}";
            using var client = api.CreateClient(api.Tokens.For(api.Owner));

            using var response = await client.PostAsJsonAsync("api/Cards/backlog",
                new { Title = title, BoardId = own.BoardId, IssueType = new { Id = other.IssueTypeId, Summary = "Task" } },
                TestContext.Current.CancellationToken);

            await ResponseBodies.ShouldBeNotFoundAsync(response);
            (await CardExistsAsync(api, title)).ShouldBeFalse();
        }

        [Fact]
        [Trait("Requirement", "FR-207")]
        public async Task CreateChildIssue_ListOfOtherBoard_Returns404()
        {
            var api = await host.GetAsync();
            var own = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            var other = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            var title = $"Child {Guid.NewGuid():N}";
            using var client = api.CreateClient(api.Tokens.For(api.Owner));

            using var response = await client.PostAsJsonAsync($"api/Cards/{own.CardId}/childissue",
                new { Title = title, CardId = own.CardId, ListId = other.ListId, BoardId = own.BoardId }, TestContext.Current.CancellationToken);

            await ResponseBodies.ShouldBeNotFoundAsync(response);
            (await CardExistsAsync(api, title)).ShouldBeFalse();
        }

        [Fact]
        [Trait("Requirement", "FR-207")]
        public async Task CheckItem_CardOfOtherBoard_Returns404()
        {
            var api = await host.GetAsync();
            var own = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            var other = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            using var client = api.CreateClient(api.Tokens.For(api.Owner));

            using var response = await client.PutAsJsonAsync($"api/CheckListItems/{own.ChecklistItemId}/checked",
                new { ListItemId = own.ChecklistItemId, CardId = other.CardId, IsChecked = true, BoardId = own.BoardId },
                TestContext.Current.CancellationToken);

            await ResponseBodies.ShouldBeNotFoundAsync(response);
            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            (await context.CheckListItems.Where(item => item.Id == own.ChecklistItemId).Select(item => item.IsChecked)
                .SingleAsync(TestContext.Current.CancellationToken)).ShouldBeFalse();
        }

        [Fact]
        [Trait("Requirement", "FR-206")]
        public async Task UpdateTitle_BodyBoardIsCallersBoard_OtherBoardsCard_Returns404()
        {
            var api = await host.GetAsync();
            var caller = await TestUsers.CreateAsync(api.Services, "other-team");
            var callers = await FixtureFactory.CreateAsync(api.Services, caller);
            var theirs = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            var titleBefore = await CardTitleAsync(api, theirs.CardId);
            using var client = api.CreateClient(api.Tokens.For(caller));

            using var response = await client.PutAsJsonAsync($"api/Cards/{theirs.CardId}/title",
                new { CardId = theirs.CardId, Title = "Taken over", BoardId = callers.BoardId }, TestContext.Current.CancellationToken);

            await ResponseBodies.ShouldBeNotFoundAsync(response);
            (await CardTitleAsync(api, theirs.CardId)).ShouldBe(titleBefore);
        }

        [Fact]
        [Trait("Requirement", "FR-206")]
        public async Task UpdateTitle_BodyBoardOfOtherBoard_ChangesOwnCardAndSignalsOwnBoard()
        {
            var api = await host.GetAsync();
            var own = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            var other = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            var title = $"Renamed {Guid.NewGuid():N}";
            using var client = api.CreateClient(api.Tokens.For(api.Owner));

            using var response = await client.PutAsJsonAsync($"api/Cards/{own.CardId}/title",
                new { CardId = own.CardId, Title = title, BoardId = other.BoardId }, TestContext.Current.CancellationToken);

            var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, text);
            (await CardTitleAsync(api, own.CardId)).ShouldBe(title);
            var signal = api.Publisher.Published.Select(message => message.Payload).OfType<CardTitleChangedMessage>()
                .Where(message => message.CardId == own.CardId).ShouldHaveSingleItem();
            signal.BoardId.ShouldBe(own.BoardId, "the board the server found, not the one the body named");
        }

        [Fact]
        [Trait("Requirement", "FR-207")]
        public async Task MoveCard_ListOnOtherBoard_Returns404AndCardStays()
        {
            var api = await host.GetAsync();
            var own = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            var other = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            using var client = api.CreateClient(api.Tokens.For(api.Owner));

            using var response = await client.PutAsJsonAsync($"api/Cards/{own.CardId}/move",
                new { CardId = own.CardId, ListId = other.ListId, Position = 0, Status = 0, UpdateId = Guid.NewGuid(), BoardId = own.BoardId },
                TestContext.Current.CancellationToken);

            await ResponseBodies.ShouldBeNotFoundAsync(response);
            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            (await context.Cards.IgnoreQueryFilters().Where(card => card.Id == own.CardId).Select(card => card.BoardListId)
                .SingleAsync(TestContext.Current.CancellationToken)).ShouldBe(own.ListId);
        }

        public static TheoryData<string> ItemsOfOtherBoard => new() { "issue type", "label", "sprint" };

        [Theory]
        [Trait("Requirement", "FR-207")]
        [MemberData(nameof(ItemsOfOtherBoard))]
        public async Task CardRequest_ItemOfOtherBoard_Returns404(string item)
        {
            var api = await host.GetAsync();
            var own = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            var other = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            using var client = api.CreateClient(api.Tokens.For(api.Owner));
            var ct = TestContext.Current.CancellationToken;

            using var response = item switch
            {
                "issue type" => await client.PutAsJsonAsync($"api/Cards/{own.CardId}/issuetype",
                    new { CardId = own.CardId, IssueTypeId = other.IssueTypeId, BoardId = own.BoardId }, ct),
                "label" => await client.PutAsJsonAsync($"api/Cards/{own.CardId}/labels",
                    new { CardId = own.CardId, LabelId = other.LabelId, BoardId = own.BoardId }, ct),
                _ => await client.PostAsJsonAsync("api/Cards",
                    new
                    {
                        Title = $"Card {Guid.NewGuid():N}",
                        BoardId = own.BoardId,
                        ListId = own.ListId,
                        IssueType = new { Id = own.IssueTypeId, Summary = "Task" },
                        SprintId = other.SprintId,
                    }, ct),
            };

            await ResponseBodies.ShouldBeNotFoundAsync(response);
        }

        [Fact]
        [Trait("Requirement", "FR-208")]
        public async Task CreateLink_TargetOnInvisibleBoard_Returns404WithoutTargetDetails()
        {
            var api = await host.GetAsync();
            var own = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            var stranger = await TestUsers.CreateAsync(api.Services, "stranger");
            var invisible = await FixtureFactory.CreateAsync(api.Services, stranger);
            using var client = api.CreateClient(api.Tokens.For(api.Owner));

            using var response = await client.PostAsJsonAsync($"api/Cards/{own.CardId}/links",
                new { SourceCardId = own.CardId, TargetCardId = invisible.CardId, Type = 0, BoardId = own.BoardId },
                TestContext.Current.CancellationToken);

            await ResponseBodies.ShouldBeNotFoundAsync(response);
            (await LinkExistsAsync(api, own.CardId, invisible.CardId)).ShouldBeFalse();
        }

        [Fact]
        [Trait("Requirement", "FR-208")]
        public async Task CreateLink_TargetOnObservedBoard_Links()
        {
            var api = await host.GetAsync();
            var own = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            var stranger = await TestUsers.CreateAsync(api.Services, "observed");
            var observed = await FixtureFactory.CreateAsync(api.Services, stranger);
            await AddBoardMemberAsync(api, observed.BoardId, api.Owner.Id, UserBoardAccess.Observer);
            using var client = api.CreateClient(api.Tokens.For(api.Owner));

            using var response = await client.PostAsJsonAsync($"api/Cards/{own.CardId}/links",
                new { SourceCardId = own.CardId, TargetCardId = observed.CardId, Type = 0, BoardId = own.BoardId },
                TestContext.Current.CancellationToken);

            // Let in, as the matrix means it: not refused. The link is stored first; the response can still be 500, because
            // the in-memory card-summary cache throws for a board with no cached summaries (a defect outside #27, found here).
            var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            response.StatusCode.ShouldNotBeOneOf([HttpStatusCode.Forbidden, HttpStatusCode.NotFound], text);
            (await LinkExistsAsync(api, own.CardId, observed.CardId)).ShouldBeTrue(text);
        }

        private static async Task<bool> CardExistsAsync(ApiTestHost api, string title)
        {
            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            return await context.Cards.IgnoreQueryFilters().AnyAsync(card => card.Title == title, TestContext.Current.CancellationToken);
        }

        private static async Task<string> CardTitleAsync(ApiTestHost api, Guid cardId)
        {
            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            return await context.Cards.IgnoreQueryFilters().Where(card => card.Id == cardId).Select(card => card.Title)
                .SingleAsync(TestContext.Current.CancellationToken);
        }

        private static async Task<bool> LinkExistsAsync(ApiTestHost api, Guid sourceCardId, Guid targetCardId)
        {
            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            return await context.Links.AnyAsync(link => link.SourceCardId == sourceCardId && link.TargetCardId == targetCardId,
                TestContext.Current.CancellationToken);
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
