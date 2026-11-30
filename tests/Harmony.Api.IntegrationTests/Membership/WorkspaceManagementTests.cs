using System.Net;
using System.Net.Http.Json;
using Harmony.Api.IntegrationTests.Harness;
using Harmony.Domain.Entities;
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
    /// The workspace creator manages the workspace (spec #27, FR-231), cannot be removed from it (FR-232), and removing a
    /// member also removes their board memberships in it (FR-233), unless that would leave a board without an Admin
    /// (FR-234). A conflict publishes nothing (FR-214).
    /// </summary>
    public class WorkspaceManagementTests(ApiTestHost host)
    {
        public const string CreatorStays = "The workspace creator cannot be removed from the workspace.";

        [Fact]
        [Trait("Requirement", "FR-231")]
        public async Task Creator_AddRemoveRenameStatusEdit_AllStored()
        {
            var api = await host.GetAsync();
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            var added = await TestUsers.CreateAsync(api.Services, "added");
            var leaving = await TestUsers.CreateAsync(api.Services, "leaving");
            await AddWorkspaceMemberAsync(api, fixture.WorkspaceId, leaving.Id);
            using var client = api.CreateClient(api.Tokens.For(api.Owner));
            var ct = TestContext.Current.CancellationToken;
            var id = fixture.WorkspaceId;

            using var add = await client.PostAsJsonAsync($"api/Workspace/{id}/members/add", new { WorkspaceId = id, UserId = added.Id }, ct);
            await BoardMembersTests.ShouldSucceedAsync(add);
            using var remove = await client.PostAsJsonAsync($"api/Workspace/{id}/members/remove", new { WorkspaceId = id, UserId = leaving.Id }, ct);
            await BoardMembersTests.ShouldSucceedAsync(remove);
            using var rename = await client.PutAsJsonAsync($"api/Workspace/{id}/rename", new { Id = id, Name = "Renamed workspace" }, ct);
            await BoardMembersTests.ShouldSucceedAsync(rename);
            using var edit = await client.PostAsJsonAsync("api/Workspace",
                new { WorkspaceId = id, Name = "Renamed workspace", Description = "Edited description", IsPublic = false }, ct);
            await BoardMembersTests.ShouldSucceedAsync(edit);
            using var status = await client.PutAsJsonAsync($"api/Workspace/{id}/status", new { Id = id, Status = WorkspaceStatus.Archived }, ct);
            await BoardMembersTests.ShouldSucceedAsync(status);

            (await BoardMembersTests.IsWorkspaceMemberAsync(api, id, added.Id)).ShouldBeTrue();
            (await BoardMembersTests.IsWorkspaceMemberAsync(api, id, leaving.Id)).ShouldBeFalse();
            var workspace = await WorkspaceAsync(api, id);
            workspace.Name.ShouldBe("Renamed workspace");
            workspace.Description.ShouldBe("Edited description");
            workspace.Status.ShouldBe(WorkspaceStatus.Archived);
        }

        [Fact]
        [Trait("Requirement", "FR-232")]
        [Trait("Requirement", "NFR-205")]
        public async Task RemoveMember_Creator_Returns409AndStays()
        {
            var api = await host.GetAsync();
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner);

            using var response = await RemoveWorkspaceMemberAsync(api, fixture.WorkspaceId, api.Owner.Id);

            await ResponseBodies.ShouldBeRefusalAsync(response, HttpStatusCode.Conflict, ResultCode.Conflict, CreatorStays);
            (await BoardMembersTests.IsWorkspaceMemberAsync(api, fixture.WorkspaceId, api.Owner.Id)).ShouldBeTrue();
            (await BoardMembersTests.BoardRoleAsync(api, fixture.BoardId, api.Owner.Id)).ShouldBe(UserBoardAccess.Admin);
        }

        [Fact]
        [Trait("Requirement", "FR-233")]
        public async Task RemoveMember_ObserverAndMemberOnTwoBoards_RemovesBoardMembershipsAndLoadsGet404()
        {
            var api = await host.GetAsync();
            var leaving = await TestUsers.CreateAsync(api.Services, "leaving");
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner,
                new FixtureOptions(BoardMembers: [(leaving.Id, UserBoardAccess.Observer)], WorkspaceMembers: [leaving.Id]));
            var secondBoard = await AddPrivateBoardAsync(api, fixture.WorkspaceId, (api.Owner.Id, UserBoardAccess.Admin), (leaving.Id, UserBoardAccess.Member));
            var ct = TestContext.Current.CancellationToken;

            using var response = await RemoveWorkspaceMemberAsync(api, fixture.WorkspaceId, leaving.Id);

            await BoardMembersTests.ShouldSucceedAsync(response);
            (await BoardMembersTests.BoardRoleAsync(api, fixture.BoardId, leaving.Id)).ShouldBeNull();
            (await BoardMembersTests.BoardRoleAsync(api, secondBoard, leaving.Id)).ShouldBeNull();
            using var client = api.CreateClient(api.Tokens.For(leaving));
            foreach (var boardId in new[] { fixture.BoardId, secondBoard })
            {
                using var load = await client.PostAsJsonAsync($"api/Board/{boardId}/load", new { BoardId = boardId, MaxCardsPerList = 10 }, ct);
                await ResponseBodies.ShouldBeNotFoundAsync(load);
            }
        }

        [Fact]
        [Trait("Requirement", "FR-234")]
        [Trait("Requirement", "NFR-205")]
        public async Task RemoveMember_OnlyAdminOfOneBoard_Returns409OneBoardNoNameKeepsMemberships()
        {
            var api = await host.GetAsync();
            var leaving = await TestUsers.CreateAsync(api.Services, "leaving");
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner,
                new FixtureOptions(BoardMembers: [(leaving.Id, UserBoardAccess.Member)], WorkspaceMembers: [leaving.Id]));
            var theirBoard = await AddPrivateBoardAsync(api, fixture.WorkspaceId, (leaving.Id, UserBoardAccess.Admin));

            using var response = await RemoveWorkspaceMemberAsync(api, fixture.WorkspaceId, leaving.Id);

            await ResponseBodies.ShouldBeRefusalAsync(response, HttpStatusCode.Conflict, ResultCode.Conflict,
                "Removing this member would leave 1 board without an Admin.");
            (await BoardMembersTests.IsWorkspaceMemberAsync(api, fixture.WorkspaceId, leaving.Id)).ShouldBeTrue();
            (await BoardMembersTests.BoardRoleAsync(api, fixture.BoardId, leaving.Id)).ShouldBe(UserBoardAccess.Member);
            (await BoardMembersTests.BoardRoleAsync(api, theirBoard, leaving.Id)).ShouldBe(UserBoardAccess.Admin);
        }

        [Fact]
        [Trait("Requirement", "FR-234")]
        public async Task RemoveMember_OnlyAdminOfTwoBoards_MessageSaysTwoBoards()
        {
            var api = await host.GetAsync();
            var leaving = await TestUsers.CreateAsync(api.Services, "leaving");
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner, new FixtureOptions(WorkspaceMembers: [leaving.Id]));
            await AddPrivateBoardAsync(api, fixture.WorkspaceId, (leaving.Id, UserBoardAccess.Admin));
            await AddPrivateBoardAsync(api, fixture.WorkspaceId, (leaving.Id, UserBoardAccess.Admin));

            using var response = await RemoveWorkspaceMemberAsync(api, fixture.WorkspaceId, leaving.Id);

            await ResponseBodies.ShouldBeRefusalAsync(response, HttpStatusCode.Conflict, ResultCode.Conflict,
                "Removing this member would leave 2 boards without an Admin.");
        }

        /// <summary>The 409s of FR-225, FR-232 and FR-234 publish nothing (FR-214).</summary>
        [Fact]
        [Trait("Requirement", "FR-214")]
        public async Task Conflicts_PublishNothing()
        {
            var api = await host.GetAsync();
            var leaving = await TestUsers.CreateAsync(api.Services, "leaving");
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner, new FixtureOptions(WorkspaceMembers: [leaving.Id]));
            await AddPrivateBoardAsync(api, fixture.WorkspaceId, (leaving.Id, UserBoardAccess.Admin));
            using var client = api.CreateClient(api.Tokens.For(api.Owner));
            var ct = TestContext.Current.CancellationToken;

            using var demote = await client.PutAsJsonAsync($"api/Board/{fixture.BoardId}/members/{api.Owner.Id}/status",
                new { BoardId = fixture.BoardId, UserId = api.Owner.Id, Access = UserBoardAccess.Member }, ct);
            using var removeAdmin = await client.DeleteAsync($"api/Board/{fixture.BoardId}/members/{api.Owner.Id}", ct);
            using var removeCreator = await RemoveWorkspaceMemberAsync(api, fixture.WorkspaceId, api.Owner.Id);
            using var removeOnlyAdmin = await RemoveWorkspaceMemberAsync(api, fixture.WorkspaceId, leaving.Id);

            foreach (var response in new[] { demote, removeAdmin, removeCreator, removeOnlyAdmin })
            {
                response.StatusCode.ShouldBe(HttpStatusCode.Conflict, await response.Content.ReadAsStringAsync(ct));
            }

            FixtureSnapshot.PublishedNaming(api.Publisher, fixture).ShouldBeEmpty();
        }

        private static async Task<HttpResponseMessage> RemoveWorkspaceMemberAsync(ApiTestHost api, Guid workspaceId, string userId)
        {
            using var client = api.CreateClient(api.Tokens.For(api.Owner));
            return await client.PostAsJsonAsync($"api/Workspace/{workspaceId}/members/remove", new { WorkspaceId = workspaceId, UserId = userId },
                TestContext.Current.CancellationToken);
        }

        private static async Task AddWorkspaceMemberAsync(ApiTestHost api, Guid workspaceId, string userId)
        {
            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            context.UserWorkspaces.Add(new UserWorkspace { WorkspaceId = workspaceId, UserId = userId });
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        private static async Task<Workspace> WorkspaceAsync(ApiTestHost api, Guid workspaceId)
        {
            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            return await context.Workspaces.AsNoTracking().IgnoreQueryFilters().SingleAsync(workspace => workspace.Id == workspaceId,
                TestContext.Current.CancellationToken);
        }

        /// <summary>Another Private board in the workspace, with the given members.</summary>
        private static async Task<Guid> AddPrivateBoardAsync(ApiTestHost api, Guid workspaceId, params (string UserId, UserBoardAccess Role)[] members)
        {
            var unique = Guid.NewGuid().ToString("N");
            var board = new Board
            {
                Id = Guid.NewGuid(),
                Title = $"Board {unique}",
                Description = "Workspace management test board",
                UserId = members[0].UserId,
                WorkspaceId = workspaceId,
                Visibility = BoardVisibility.Private,
                Type = BoardType.Kanban,
                Key = $"W{unique[..5].ToUpperInvariant()}",
            };

            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            context.Boards.Add(board);
            foreach (var (userId, role) in members)
            {
                context.UserBoards.Add(new UserBoard { BoardId = board.Id, UserId = userId, Access = role });
            }

            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
            return board.Id;
        }
    }
}
