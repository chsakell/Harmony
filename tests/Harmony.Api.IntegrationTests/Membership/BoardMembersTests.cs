using System.Net;
using System.Net.Http.Json;
using Harmony.Api.IntegrationTests.Harness;
using Harmony.Domain.Enums;
using Harmony.Persistence.DbContext;
using Harmony.Shared.Wrapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace Harmony.Api.IntegrationTests.Membership
{
    /// <summary>
    /// Only a board Admin manages the board's members, only from among the workspace's members, and a board keeps at
    /// least one Admin (spec #27, FR-223 to FR-225). Adding a user to a card follows FR-226.
    /// </summary>
    public class BoardMembersTests(ApiTestHost host)
    {
        public const string AskCreator = "Only the workspace creator can add new people to this workspace.";

        public const string AskBoardAdmin = "Only a board Admin can add new people to this board.";

        public const string LastAdmin = "A board must keep at least one Admin.";

        [Fact]
        [Trait("Requirement", "FR-223")]
        public async Task SetStatus_MemberPromotesSelf_Returns403AndStaysMember()
        {
            var api = await host.GetAsync();
            var member = await TestUsers.CreateAsync(api.Services, "member");
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner,
                new FixtureOptions(BoardMembers: [(member.Id, UserBoardAccess.Member)], WorkspaceMembers: [member.Id]));
            using var client = api.CreateClient(api.Tokens.For(member));

            using var response = await client.PutAsJsonAsync($"api/Board/{fixture.BoardId}/members/{member.Id}/status",
                new { BoardId = fixture.BoardId, UserId = member.Id, Access = UserBoardAccess.Admin }, TestContext.Current.CancellationToken);

            await ResponseBodies.ShouldBeForbiddenAsync(response);
            (await BoardRoleAsync(api, fixture.BoardId, member.Id)).ShouldBe(UserBoardAccess.Member);
        }

        [Fact]
        [Trait("Requirement", "FR-224")]
        public async Task AddMember_AdminAddsWorkspaceMember_AsObserverThenMemberThenRemoves()
        {
            var api = await host.GetAsync();
            var colleague = await TestUsers.CreateAsync(api.Services, "colleague");
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner, new FixtureOptions(WorkspaceMembers: [colleague.Id]));
            using var client = api.CreateClient(api.Tokens.For(api.Owner));
            var ct = TestContext.Current.CancellationToken;

            using var add = await client.PostAsJsonAsync($"api/Board/{fixture.BoardId}/members",
                new { BoardId = fixture.BoardId, UserId = colleague.Id, Access = UserBoardAccess.Observer }, ct);
            await ShouldSucceedAsync(add);
            (await BoardRoleAsync(api, fixture.BoardId, colleague.Id)).ShouldBe(UserBoardAccess.Observer);

            using var promote = await client.PutAsJsonAsync($"api/Board/{fixture.BoardId}/members/{colleague.Id}/status",
                new { BoardId = fixture.BoardId, UserId = colleague.Id, Access = UserBoardAccess.Member }, ct);
            await ShouldSucceedAsync(promote);
            (await BoardRoleAsync(api, fixture.BoardId, colleague.Id)).ShouldBe(UserBoardAccess.Member);

            using var remove = await client.DeleteAsync($"api/Board/{fixture.BoardId}/members/{colleague.Id}", ct);
            await ShouldSucceedAsync(remove);
            (await BoardRoleAsync(api, fixture.BoardId, colleague.Id)).ShouldBeNull();
        }

        [Fact]
        [Trait("Requirement", "FR-224")]
        [Trait("Requirement", "NFR-205")]
        public async Task AddMember_AdminAddsOutsider_Returns403AskCreatorBodyAndAddsNobody()
        {
            var api = await host.GetAsync();
            var outsider = await TestUsers.CreateAsync(api.Services, "outsider");
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            using var client = api.CreateClient(api.Tokens.For(api.Owner));

            using var response = await client.PostAsJsonAsync($"api/Board/{fixture.BoardId}/members",
                new { BoardId = fixture.BoardId, UserId = outsider.Id, Access = UserBoardAccess.Member }, TestContext.Current.CancellationToken);

            await ResponseBodies.ShouldBeForbiddenAsync(response, AskCreator);
            (await BoardRoleAsync(api, fixture.BoardId, outsider.Id)).ShouldBeNull();
            (await IsWorkspaceMemberAsync(api, fixture.WorkspaceId, outsider.Id)).ShouldBeFalse();
        }

        [Fact]
        [Trait("Requirement", "FR-225")]
        [Trait("Requirement", "NFR-205")]
        public async Task LastAdmin_DemoteOrRemove_Returns409AndStaysAdmin()
        {
            var api = await host.GetAsync();
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            using var client = api.CreateClient(api.Tokens.For(api.Owner));
            var ct = TestContext.Current.CancellationToken;

            using var demote = await client.PutAsJsonAsync($"api/Board/{fixture.BoardId}/members/{api.Owner.Id}/status",
                new { BoardId = fixture.BoardId, UserId = api.Owner.Id, Access = UserBoardAccess.Member }, ct);
            using var remove = await client.DeleteAsync($"api/Board/{fixture.BoardId}/members/{api.Owner.Id}", ct);

            await ResponseBodies.ShouldBeRefusalAsync(demote, HttpStatusCode.Conflict, ResultCode.Conflict, LastAdmin);
            await ResponseBodies.ShouldBeRefusalAsync(remove, HttpStatusCode.Conflict, ResultCode.Conflict, LastAdmin);
            (await BoardRoleAsync(api, fixture.BoardId, api.Owner.Id)).ShouldBe(UserBoardAccess.Admin);
        }

        [Fact]
        [Trait("Requirement", "FR-225")]
        public async Task SecondAdmin_DemoteOrRemove_Succeeds()
        {
            var api = await host.GetAsync();
            var second = await TestUsers.CreateAsync(api.Services, "admin2");
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner,
                new FixtureOptions(BoardMembers: [(second.Id, UserBoardAccess.Admin)], WorkspaceMembers: [second.Id]));
            using var client = api.CreateClient(api.Tokens.For(api.Owner));
            var ct = TestContext.Current.CancellationToken;

            using var demote = await client.PutAsJsonAsync($"api/Board/{fixture.BoardId}/members/{api.Owner.Id}/status",
                new { BoardId = fixture.BoardId, UserId = api.Owner.Id, Access = UserBoardAccess.Member }, ct);
            await ShouldSucceedAsync(demote);
            (await BoardRoleAsync(api, fixture.BoardId, api.Owner.Id)).ShouldBe(UserBoardAccess.Member);

            using var secondClient = api.CreateClient(api.Tokens.For(second));
            using var remove = await secondClient.DeleteAsync($"api/Board/{fixture.BoardId}/members/{api.Owner.Id}", ct);
            await ShouldSucceedAsync(remove);
            (await BoardRoleAsync(api, fixture.BoardId, api.Owner.Id)).ShouldBeNull();
        }

        [Fact]
        [Trait("Requirement", "FR-226")]
        public async Task AddCardMember_MemberAddsObserver_AddsToCard()
        {
            var api = await host.GetAsync();
            var member = await TestUsers.CreateAsync(api.Services, "member");
            var observer = await TestUsers.CreateAsync(api.Services, "observer");
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner, new FixtureOptions(
                BoardMembers: [(member.Id, UserBoardAccess.Member), (observer.Id, UserBoardAccess.Observer)],
                WorkspaceMembers: [member.Id, observer.Id]));

            using var response = await AddCardMemberAsync(api, member, fixture, observer.Id);

            await ShouldSucceedAsync(response);
            (await IsCardMemberAsync(api, fixture.CardId, observer.Id)).ShouldBeTrue();
            (await BoardRoleAsync(api, fixture.BoardId, observer.Id)).ShouldBe(UserBoardAccess.Observer);
        }

        [Fact]
        [Trait("Requirement", "FR-226")]
        [Trait("Requirement", "NFR-205")]
        public async Task AddCardMember_MemberAddsWorkspaceMemberWithoutAccess_Returns403BoardAdminBody()
        {
            var api = await host.GetAsync();
            var member = await TestUsers.CreateAsync(api.Services, "member");
            var colleague = await TestUsers.CreateAsync(api.Services, "colleague");
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner, new FixtureOptions(
                BoardMembers: [(member.Id, UserBoardAccess.Member)], WorkspaceMembers: [member.Id, colleague.Id]));

            using var response = await AddCardMemberAsync(api, member, fixture, colleague.Id);

            await ResponseBodies.ShouldBeForbiddenAsync(response, AskBoardAdmin);
            (await IsCardMemberAsync(api, fixture.CardId, colleague.Id)).ShouldBeFalse();
            (await BoardRoleAsync(api, fixture.BoardId, colleague.Id)).ShouldBeNull();
        }

        [Fact]
        [Trait("Requirement", "FR-226")]
        public async Task AddCardMember_AdminAddsWorkspaceMember_AddsToCardAndBoardAsMember()
        {
            var api = await host.GetAsync();
            var colleague = await TestUsers.CreateAsync(api.Services, "colleague");
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner, new FixtureOptions(WorkspaceMembers: [colleague.Id]));

            using var response = await AddCardMemberAsync(api, api.Owner, fixture, colleague.Id);

            await ShouldSucceedAsync(response);
            (await IsCardMemberAsync(api, fixture.CardId, colleague.Id)).ShouldBeTrue();
            (await BoardRoleAsync(api, fixture.BoardId, colleague.Id)).ShouldBe(UserBoardAccess.Member);
        }

        [Fact]
        [Trait("Requirement", "FR-226")]
        public async Task AddCardMember_AdminAddsOutsider_Returns403()
        {
            var api = await host.GetAsync();
            var outsider = await TestUsers.CreateAsync(api.Services, "outsider");
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner);

            using var response = await AddCardMemberAsync(api, api.Owner, fixture, outsider.Id);

            await ResponseBodies.ShouldBeForbiddenAsync(response, AskCreator);
            (await IsCardMemberAsync(api, fixture.CardId, outsider.Id)).ShouldBeFalse();
            (await BoardRoleAsync(api, fixture.BoardId, outsider.Id)).ShouldBeNull();
            (await IsWorkspaceMemberAsync(api, fixture.WorkspaceId, outsider.Id)).ShouldBeFalse();
        }

        /// <summary>
        /// A workspace member on a Workspace board has the Member level without a board role (FR-205), so they are added
        /// to the card only; the board gains no member.
        /// </summary>
        [Fact]
        [Trait("Requirement", "FR-226")]
        [Trait("Requirement", "FR-205")]
        public async Task AddCardMember_InsiderAddsSelfOnWorkspaceBoard_AddsToCardOnlyAndReturns200()
        {
            var api = await host.GetAsync();
            var insider = await TestUsers.CreateAsync(api.Services, "insider");
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner,
                new FixtureOptions(Visibility: BoardVisibility.Workspace, WorkspaceMembers: [insider.Id]));

            using var response = await AddCardMemberAsync(api, insider, fixture, insider.Id);

            await ShouldSucceedAsync(response);
            (await IsCardMemberAsync(api, fixture.CardId, insider.Id)).ShouldBeTrue();
            (await BoardRoleAsync(api, fixture.BoardId, insider.Id)).ShouldBeNull();
        }

        internal static async Task ShouldSucceedAsync(HttpResponseMessage response)
        {
            var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, text);
            text.ShouldContain("\"succeeded\":true", Case.Sensitive, text);
        }

        internal static async Task<UserBoardAccess?> BoardRoleAsync(ApiTestHost api, Guid boardId, string userId)
        {
            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            return await context.UserBoards.Where(member => member.BoardId == boardId && member.UserId == userId)
                .Select(member => (UserBoardAccess?)member.Access).SingleOrDefaultAsync(TestContext.Current.CancellationToken);
        }

        internal static async Task<bool> IsWorkspaceMemberAsync(ApiTestHost api, Guid workspaceId, string userId)
        {
            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            return await context.UserWorkspaces.AnyAsync(member => member.WorkspaceId == workspaceId && member.UserId == userId,
                TestContext.Current.CancellationToken);
        }

        private static async Task<bool> IsCardMemberAsync(ApiTestHost api, Guid cardId, string userId)
        {
            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            return await context.UserCards.AnyAsync(member => member.CardId == cardId && member.UserId == userId, TestContext.Current.CancellationToken);
        }

        private static async Task<HttpResponseMessage> AddCardMemberAsync(ApiTestHost api, TestUser caller, Fixture fixture, string userId)
        {
            using var client = api.CreateClient(api.Tokens.For(caller));
            return await client.PostAsJsonAsync($"api/Cards/{fixture.CardId}/members",
                new { CardId = fixture.CardId, UserId = userId, BoardId = fixture.BoardId }, TestContext.Current.CancellationToken);
        }
    }
}
