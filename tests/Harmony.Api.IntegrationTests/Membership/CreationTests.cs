using System.Net;
using System.Net.Http.Json;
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
    /// Creating a board needs workspace membership (FR-212), and creating a workspace needs only a login, while an ID
    /// makes the request an edit of an existing workspace (FR-213).
    /// </summary>
    public class CreationTests(ApiTestHost host)
    {
        [Fact]
        [Trait("Requirement", "FR-201")]
        [Trait("Requirement", "FR-212")]
        public async Task CreateBoard_NonMember_Returns404()
        {
            var api = await host.GetAsync();
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            using var client = api.CreateClient(api.Tokens.For(api.NonMember));
            var title = $"Board {Guid.NewGuid():N}";

            using var response = await client.PostAsJsonAsync("api/Board", Board(title, fixture.WorkspaceId), TestContext.Current.CancellationToken);

            await ResponseBodies.ShouldBeNotFoundAsync(response);
            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            (await context.Boards.AnyAsync(board => board.Title == title, TestContext.Current.CancellationToken)).ShouldBeFalse();
        }

        [Fact]
        [Trait("Requirement", "FR-212")]
        public async Task CreateBoard_WorkspaceMemberNotCreator_CreatesBoardWithCallerOnlyAdmin()
        {
            var api = await host.GetAsync();
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            var member = await TestUsers.CreateAsync(api.Services, "workspace-member");
            await AddWorkspaceMemberAsync(api, fixture.WorkspaceId, member.Id);
            using var client = api.CreateClient(api.Tokens.For(member));
            var title = $"Board {Guid.NewGuid():N}";

            using var response = await client.PostAsJsonAsync("api/Board", Board(title, fixture.WorkspaceId), TestContext.Current.CancellationToken);

            var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, text);
            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            var board = await context.Boards.SingleAsync(board => board.Title == title, TestContext.Current.CancellationToken);
            board.WorkspaceId.ShouldBe(fixture.WorkspaceId);
            var members = await context.UserBoards.Where(userBoard => userBoard.BoardId == board.Id)
                .Select(userBoard => new { userBoard.UserId, userBoard.Access }).ToListAsync(TestContext.Current.CancellationToken);
            members.ShouldHaveSingleItem().ShouldBe(new { UserId = member.Id, Access = UserBoardAccess.Admin });
        }

        [Fact]
        [Trait("Requirement", "FR-213")]
        public async Task CreateWorkspace_NoId_CreatesWithCallerCreatorAndOnlyMember()
        {
            var api = await host.GetAsync();
            var caller = await TestUsers.CreateAsync(api.Services, "workspace-creator");
            using var client = api.CreateClient(api.Tokens.For(caller));
            var name = $"W {Guid.NewGuid():N}"[..30];

            using var response = await client.PostAsJsonAsync("api/Workspace", new { Name = name, Description = "Created", IsPublic = false },
                TestContext.Current.CancellationToken);

            var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, text);
            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            var workspace = await context.Workspaces.SingleAsync(workspace => workspace.Name == name, TestContext.Current.CancellationToken);
            workspace.UserId.ShouldBe(caller.Id);
            (await context.UserWorkspaces.Where(member => member.WorkspaceId == workspace.Id).Select(member => member.UserId)
                .ToListAsync(TestContext.Current.CancellationToken)).ShouldBe([caller.Id]);
        }

        [Fact]
        [Trait("Requirement", "FR-213")]
        public async Task CreateWorkspace_RandomId_Returns404AndCreatesNothing()
        {
            var api = await host.GetAsync();
            using var client = api.CreateClient(api.Tokens.For(api.Owner));
            var name = $"W {Guid.NewGuid():N}"[..30];

            using var response = await client.PostAsJsonAsync("api/Workspace",
                new { WorkspaceId = Guid.NewGuid(), Name = name, Description = "Edit", IsPublic = false }, TestContext.Current.CancellationToken);

            await ResponseBodies.ShouldBeNotFoundAsync(response);
            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            (await context.Workspaces.IgnoreQueryFilters().AnyAsync(workspace => workspace.Name == name, TestContext.Current.CancellationToken))
                .ShouldBeFalse();
        }

        [Fact]
        [Trait("Requirement", "FR-213")]
        public async Task CreateWorkspace_ArchivedWorkspaceId_Returns404AndCreatesNothing()
        {
            var api = await host.GetAsync();
            var archivedId = Guid.NewGuid();
            using (var setup = api.Services.CreateScope())
            {
                var setupContext = setup.ServiceProvider.GetRequiredService<HarmonyContext>();
                setupContext.Workspaces.Add(new Workspace
                {
                    Id = archivedId,
                    Name = $"Archived {Guid.NewGuid():N}"[..30],
                    Description = "Archived",
                    UserId = api.Owner.Id,
                    Status = WorkspaceStatus.Archived,
                });
                setupContext.UserWorkspaces.Add(new UserWorkspace { WorkspaceId = archivedId, UserId = api.Owner.Id });
                await setupContext.SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            using var client = api.CreateClient(api.Tokens.For(api.Owner));
            var name = $"W {Guid.NewGuid():N}"[..30];

            using var response = await client.PostAsJsonAsync("api/Workspace",
                new { WorkspaceId = archivedId, Name = name, Description = "Edit", IsPublic = false }, TestContext.Current.CancellationToken);

            await ResponseBodies.ShouldBeNotFoundAsync(response);
            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            (await context.Workspaces.IgnoreQueryFilters().AnyAsync(workspace => workspace.Name == name, TestContext.Current.CancellationToken))
                .ShouldBeFalse();
        }

        private static object Board(string title, Guid workspaceId) => new
        {
            Title = title,
            Description = "Created by a test",
            WorkspaceId = workspaceId.ToString(),
            Visibility = BoardVisibility.Private,
            BoardType = BoardType.Kanban,
            Key = "CRT",
        };

        private static async Task AddWorkspaceMemberAsync(ApiTestHost api, Guid workspaceId, string userId)
        {
            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            context.UserWorkspaces.Add(new UserWorkspace { WorkspaceId = workspaceId, UserId = userId });
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }
    }
}
