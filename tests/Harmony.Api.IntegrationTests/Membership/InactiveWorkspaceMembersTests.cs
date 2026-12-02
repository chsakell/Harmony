using System.Net.Http.Json;
using Harmony.Api.IntegrationTests.Harness;
using Harmony.Domain.Enums;
using Harmony.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace Harmony.Api.IntegrationTests.Membership
{
    /// <summary>
    /// The authorization step reads a workspace whatever its status, so the creator of an archived workspace reaches the
    /// member handlers, which read only active workspaces. An inactive workspace is answered as one that is not there,
    /// as an edit of it is (spec #27, FR-213): 404, and nothing is stored or published (#34).
    /// </summary>
    public class InactiveWorkspaceMembersTests(ApiTestHost host)
    {
        [Fact]
        [Trait("Bug", "34")]
        public async Task RemoveMember_ArchivedWorkspace_Returns404AndKeepsMemberships()
        {
            var api = await host.GetAsync();
            var leaving = await TestUsers.CreateAsync(api.Services, "leaving");
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner,
                new FixtureOptions(BoardMembers: [(leaving.Id, UserBoardAccess.Member)], WorkspaceMembers: [leaving.Id]));
            await ArchiveAsync(api, fixture.WorkspaceId);
            using var client = api.CreateClient(api.Tokens.For(api.Owner));

            using var response = await client.PostAsJsonAsync($"api/Workspace/{fixture.WorkspaceId}/members/remove",
                new { WorkspaceId = fixture.WorkspaceId, UserId = leaving.Id }, TestContext.Current.CancellationToken);

            await ResponseBodies.ShouldBeNotFoundAsync(response);
            (await BoardMembersTests.IsWorkspaceMemberAsync(api, fixture.WorkspaceId, leaving.Id)).ShouldBeTrue();
            (await BoardMembersTests.BoardRoleAsync(api, fixture.BoardId, leaving.Id)).ShouldBe(UserBoardAccess.Member);
            FixtureSnapshot.PublishedNaming(api.Publisher, fixture).ShouldBeEmpty();
        }

        [Fact]
        [Trait("Bug", "34")]
        public async Task AddMember_ArchivedWorkspace_Returns404AndStoresNothing()
        {
            var api = await host.GetAsync();
            var joining = await TestUsers.CreateAsync(api.Services, "joining");
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            await ArchiveAsync(api, fixture.WorkspaceId);
            using var client = api.CreateClient(api.Tokens.For(api.Owner));

            using var response = await client.PostAsJsonAsync($"api/Workspace/{fixture.WorkspaceId}/members/add",
                new { WorkspaceId = fixture.WorkspaceId, UserId = joining.Id }, TestContext.Current.CancellationToken);

            await ResponseBodies.ShouldBeNotFoundAsync(response);
            (await BoardMembersTests.IsWorkspaceMemberAsync(api, fixture.WorkspaceId, joining.Id)).ShouldBeFalse();
            FixtureSnapshot.PublishedNaming(api.Publisher, fixture).ShouldBeEmpty();
        }

        private static async Task ArchiveAsync(ApiTestHost api, Guid workspaceId)
        {
            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            var workspace = await context.Workspaces.SingleAsync(item => item.Id == workspaceId, TestContext.Current.CancellationToken);
            workspace.Status = WorkspaceStatus.Archived;
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }
    }
}
