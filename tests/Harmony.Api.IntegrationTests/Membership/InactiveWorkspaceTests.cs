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
    /// The authorization step reads a workspace whatever its status, so the creator of an inactive (Archived or Deleted)
    /// workspace reaches the rename, status and info handlers, which read only active workspaces. An inactive workspace is
    /// answered as one that is not there, as the member calls (#34) and an edit (spec #27, FR-213) answer it: 404 with the
    /// standard body, and nothing changes (#38).
    /// </summary>
    public class InactiveWorkspaceTests(ApiTestHost host)
    {
        [Theory]
        [Trait("Bug", "38")]
        [InlineData(WorkspaceStatus.Archived)]
        [InlineData(WorkspaceStatus.Deleted)]
        public async Task Rename_InactiveWorkspace_Returns404AndKeepsName(WorkspaceStatus status)
        {
            var api = await host.GetAsync();
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            var before = await SetStatusAsync(api, fixture.WorkspaceId, status);
            using var client = api.CreateClient(api.Tokens.For(api.Owner));

            using var response = await client.PutAsJsonAsync($"api/Workspace/{fixture.WorkspaceId}/rename",
                new { Id = fixture.WorkspaceId, Name = "Renamed" }, TestContext.Current.CancellationToken);

            await ResponseBodies.ShouldBeNotFoundAsync(response);
            var after = await ReadAsync(api, fixture.WorkspaceId);
            after.Name.ShouldBe(before.Name);
            after.Status.ShouldBe(status);
        }

        [Theory]
        [Trait("Bug", "38")]
        [InlineData(WorkspaceStatus.Archived)]
        [InlineData(WorkspaceStatus.Deleted)]
        public async Task UpdateStatus_InactiveWorkspace_Returns404AndKeepsStatus(WorkspaceStatus status)
        {
            var api = await host.GetAsync();
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            await SetStatusAsync(api, fixture.WorkspaceId, status);
            using var client = api.CreateClient(api.Tokens.For(api.Owner));

            using var response = await client.PutAsJsonAsync($"api/Workspace/{fixture.WorkspaceId}/status",
                new { Id = fixture.WorkspaceId, Status = WorkspaceStatus.Active }, TestContext.Current.CancellationToken);

            await ResponseBodies.ShouldBeNotFoundAsync(response);
            (await ReadAsync(api, fixture.WorkspaceId)).Status.ShouldBe(status);
        }

        [Theory]
        [Trait("Bug", "38")]
        [InlineData(WorkspaceStatus.Archived)]
        [InlineData(WorkspaceStatus.Deleted)]
        public async Task GetInfo_InactiveWorkspace_Returns404(WorkspaceStatus status)
        {
            var api = await host.GetAsync();
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            await SetStatusAsync(api, fixture.WorkspaceId, status);
            using var client = api.CreateClient(api.Tokens.For(api.Owner));

            using var response = await client.GetAsync($"api/Workspace/{fixture.WorkspaceId}/info",
                TestContext.Current.CancellationToken);

            await ResponseBodies.ShouldBeNotFoundAsync(response);
        }

        /// <summary>
        /// Sets the workspace's status directly and returns the stored workspace: its status is already the new one, its
        /// other values are those before the request under test.
        /// </summary>
        private static async Task<Workspace> SetStatusAsync(ApiTestHost api, Guid workspaceId, WorkspaceStatus status)
        {
            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            var workspace = await context.Workspaces.SingleAsync(item => item.Id == workspaceId, TestContext.Current.CancellationToken);
            workspace.Status = status;
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
            return workspace;
        }

        /// <summary>Reads the workspace whatever its status, past the Active-only query filter.</summary>
        private static async Task<Workspace> ReadAsync(ApiTestHost api, Guid workspaceId)
        {
            using var scope = api.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            return await context.Workspaces.IgnoreQueryFilters().AsNoTracking()
                .SingleAsync(item => item.Id == workspaceId, TestContext.Current.CancellationToken);
        }
    }
}
