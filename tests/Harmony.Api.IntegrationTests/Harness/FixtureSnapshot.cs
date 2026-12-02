using System.Text.Json;
using System.Text.Json.Serialization;
using Harmony.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Harmony.Api.IntegrationTests.Harness
{
    /// <summary>
    /// The stored state a refused request must leave unchanged (spec #27, FR-214; plan, <i>FR-214 comparison</i>): the
    /// fixture's workspace and the workspaces the caller created, the workspace's members and boards, and every row of
    /// those boards and their cards, each set serialized in key order with its update times. Two snapshots are equal
    /// only when nothing was added, removed or changed.
    /// </summary>
    public static class FixtureSnapshot
    {
        private static readonly JsonSerializerOptions Json = new()
        {
            ReferenceHandler = ReferenceHandler.IgnoreCycles,
            WriteIndented = true,
        };

        public static async Task<string> TakeAsync(IServiceProvider services, Fixture fixture, string callerId)
        {
            using var scope = services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<HarmonyContext>();
            var ct = TestContextCancellation();

            var workspaces = await context.Workspaces.AsNoTracking().IgnoreQueryFilters()
                .Where(workspace => workspace.Id == fixture.WorkspaceId || workspace.UserId == callerId)
                .OrderBy(workspace => workspace.Id).ToListAsync(ct);
            var workspaceMembers = await context.UserWorkspaces.AsNoTracking().IgnoreQueryFilters()
                .Where(member => member.WorkspaceId == fixture.WorkspaceId)
                .OrderBy(member => member.UserId).ToListAsync(ct);
            var boards = await context.Boards.AsNoTracking().IgnoreQueryFilters()
                .Where(board => board.WorkspaceId == fixture.WorkspaceId)
                .OrderBy(board => board.Id).ToListAsync(ct);
            var boardIds = boards.Select(board => board.Id).ToList();

            var boardMembers = await context.UserBoards.AsNoTracking().IgnoreQueryFilters()
                .Where(member => boardIds.Contains(member.BoardId))
                .OrderBy(member => member.BoardId).ThenBy(member => member.UserId).ToListAsync(ct);
            var lists = await context.BoardLists.AsNoTracking().IgnoreQueryFilters()
                .Where(list => boardIds.Contains(list.BoardId)).OrderBy(list => list.Id).ToListAsync(ct);
            var issueTypes = await context.IssueTypes.AsNoTracking().IgnoreQueryFilters()
                .Where(issueType => boardIds.Contains(issueType.BoardId)).OrderBy(issueType => issueType.Id).ToListAsync(ct);
            var sprints = await context.Sprints.AsNoTracking().IgnoreQueryFilters()
                .Where(sprint => boardIds.Contains(sprint.BoardId)).OrderBy(sprint => sprint.Id).ToListAsync(ct);
            var labels = await context.Labels.AsNoTracking().IgnoreQueryFilters()
                .Where(label => boardIds.Contains(label.BoardId)).OrderBy(label => label.Id).ToListAsync(ct);
            var retrospectives = await context.Retrospectives.AsNoTracking().IgnoreQueryFilters()
                .Where(retrospective => retrospective.ParentBoardId != null && boardIds.Contains(retrospective.ParentBoardId.Value))
                .OrderBy(retrospective => retrospective.Id).ToListAsync(ct);

            var listIds = lists.Select(list => list.Id).ToList();
            var issueTypeIds = issueTypes.Select(issueType => issueType.Id).ToList();
            var cards = await context.Cards.AsNoTracking().IgnoreQueryFilters()
                .Where(card => (card.BoardListId != null && listIds.Contains(card.BoardListId.Value))
                    || (card.IssueTypeId != null && issueTypeIds.Contains(card.IssueTypeId.Value)))
                .OrderBy(card => card.Id).ToListAsync(ct);
            var cardIds = cards.Select(card => card.Id).ToList();

            var cardMembers = await context.UserCards.AsNoTracking().IgnoreQueryFilters()
                .Where(member => cardIds.Contains(member.CardId))
                .OrderBy(member => member.CardId).ThenBy(member => member.UserId).ToListAsync(ct);
            var cardLabels = await context.CardLabels.AsNoTracking().IgnoreQueryFilters()
                .Where(cardLabel => cardIds.Contains(cardLabel.CardId))
                .OrderBy(cardLabel => cardLabel.CardId).ThenBy(cardLabel => cardLabel.LabelId).ToListAsync(ct);
            var checkLists = await context.CheckLists.AsNoTracking().IgnoreQueryFilters()
                .Where(checkList => cardIds.Contains(checkList.CardId)).OrderBy(checkList => checkList.Id).ToListAsync(ct);
            var checkListIds = checkLists.Select(checkList => checkList.Id).ToList();
            var checkListItems = await context.CheckListItems.AsNoTracking().IgnoreQueryFilters()
                .Where(item => checkListIds.Contains(item.CheckListId)).OrderBy(item => item.Id).ToListAsync(ct);
            var comments = await context.Comments.AsNoTracking().IgnoreQueryFilters()
                .Where(comment => cardIds.Contains(comment.CardId)).OrderBy(comment => comment.Id).ToListAsync(ct);
            var attachments = await context.Attachments.AsNoTracking().IgnoreQueryFilters()
                .Where(attachment => cardIds.Contains(attachment.CardId)).OrderBy(attachment => attachment.Id).ToListAsync(ct);
            var links = await context.Links.AsNoTracking().IgnoreQueryFilters()
                .Where(link => cardIds.Contains(link.SourceCardId) || cardIds.Contains(link.TargetCardId))
                .OrderBy(link => link.Id).ToListAsync(ct);
            var activities = await context.CardActivities.AsNoTracking().IgnoreQueryFilters()
                .Where(activity => cardIds.Contains(activity.CardId)).OrderBy(activity => activity.Id).ToListAsync(ct);

            return JsonSerializer.Serialize(new
            {
                workspaces,
                workspaceMembers,
                boards,
                boardMembers,
                lists,
                issueTypes,
                sprints,
                labels,
                retrospectives,
                cards,
                cardMembers,
                cardLabels,
                checkLists,
                checkListItems,
                comments,
                attachments,
                links,
                activities,
            }, Json);
        }

        /// <summary>The publisher's messages whose payload names any of the fixture's IDs (FR-214).</summary>
        public static IReadOnlyList<PublishedMessage> PublishedNaming(RecordingNotificationsPublisher publisher, Fixture fixture)
        {
            var ids = new[]
            {
                fixture.WorkspaceId, fixture.BoardId, fixture.ListId, fixture.IssueTypeId, fixture.SprintId, fixture.CardId, fixture.Card2Id,
                fixture.ChecklistId, fixture.ChecklistItemId, fixture.CommentId, fixture.LabelId, fixture.LinkId, fixture.AttachmentId,
            }.Select(id => id.ToString()).ToList();

            return publisher.Published
                .Where(message => JsonSerializer.Serialize(message.Payload, Json) is var payload
                    && ids.Any(id => payload.Contains(id, StringComparison.OrdinalIgnoreCase)))
                .ToList();
        }

        private static CancellationToken TestContextCancellation() => Xunit.TestContext.Current.CancellationToken;
    }
}
