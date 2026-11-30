using Harmony.Domain.Entities;
using Harmony.Domain.Enums;
using Harmony.Persistence.DbContext;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace Harmony.Api.IntegrationTests.Harness
{
    /// <summary>The FR-214 comparison sees a change to any part of a fixture, so an equal snapshot means nothing changed.</summary>
    public class FixtureSnapshotTests(ApiTestHost host)
    {
        [Fact]
        [Trait("Requirement", "FR-214")]
        public async Task Take_Unchanged_IsEqual()
        {
            var api = await host.GetAsync();
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            var caller = await TestUsers.CreateAsync(api.Services, "snapshot");

            (await FixtureSnapshot.TakeAsync(api.Services, fixture, caller.Id))
                .ShouldBe(await FixtureSnapshot.TakeAsync(api.Services, fixture, caller.Id));
        }

        [Theory]
        [Trait("Requirement", "FR-214")]
        [InlineData("card title")]
        [InlineData("checklist item")]
        [InlineData("board member")]
        [InlineData("workspace member")]
        [InlineData("caller's new workspace")]
        public async Task Take_AfterChange_Differs(string change)
        {
            var api = await host.GetAsync();
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            var caller = await TestUsers.CreateAsync(api.Services, "snapshot");
            var before = await FixtureSnapshot.TakeAsync(api.Services, fixture, caller.Id);

            using (var scope = api.Services.CreateScope())
            {
                var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
                switch (change)
                {
                    case "card title":
                        context.Cards.Single(card => card.Id == fixture.CardId).Title = "Changed";
                        break;
                    case "checklist item":
                        context.CheckListItems.Single(item => item.Id == fixture.ChecklistItemId).IsChecked = true;
                        break;
                    case "board member":
                        context.UserBoards.Add(new UserBoard { BoardId = fixture.BoardId, UserId = caller.Id, Access = UserBoardAccess.Observer });
                        break;
                    case "workspace member":
                        context.UserWorkspaces.Add(new UserWorkspace { WorkspaceId = fixture.WorkspaceId, UserId = caller.Id });
                        break;
                    default:
                        context.Workspaces.Add(new Workspace
                        {
                            Id = Guid.NewGuid(),
                            Name = "Created by the caller",
                            Description = "Snapshot test",
                            UserId = caller.Id,
                            Status = WorkspaceStatus.Active,
                        });
                        break;
                }

                await context.SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            (await FixtureSnapshot.TakeAsync(api.Services, fixture, caller.Id)).ShouldNotBe(before, change);
        }
    }
}
