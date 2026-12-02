using Harmony.Application.Authorization;
using Harmony.Application.Contracts.Services.Authorization;
using Harmony.Domain.Enums;
using Harmony.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;

namespace Harmony.Infrastructure.Services.Authorization
{
    /// <summary>
    /// One query per resolution and one per facts read. Every query ignores the query filters, so that child cards
    /// and boards in inactive workspaces resolve: what an inactive workspace allows is decided by the handlers, as
    /// before.
    /// </summary>
    public class ResourceAccessService(HarmonyContext context) : IResourceAccessService
    {
        public async Task<Guid?> GetOwningBoardAsync(ResourceKind kind, Guid id)
        {
            var owners = await GetOwningBoardsAsync(kind, [id]);

            return owners.TryGetValue(id, out var boardId) ? boardId : null;
        }

        public async Task<IReadOnlyDictionary<Guid, Guid>> GetOwningBoardsAsync(ResourceKind kind, IReadOnlyCollection<Guid> ids)
        {
            ArgumentNullException.ThrowIfNull(ids);

            if (ids.Count == 0)
            {
                return new Dictionary<Guid, Guid>();
            }

            var owners = await Owners(kind, ids.Distinct().ToList()).ToListAsync();

            var boards = new Dictionary<Guid, Guid>();
            foreach (var owner in owners)
            {
                if (owner.BoardId is { } boardId)
                {
                    boards[owner.Id] = boardId;
                }
            }

            return boards;
        }

        public Task<BoardAccessFacts?> GetBoardAccessAsync(Guid boardId, string userId) =>
            context.Boards
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(board => board.Id == boardId)
                .Select(board => new BoardAccessFacts(
                    board.Id,
                    board.WorkspaceId,
                    board.Visibility,
                    context.UserBoards
                        .Where(member => member.BoardId == board.Id && member.UserId == userId)
                        .Select(member => (UserBoardAccess?)member.Access)
                        .FirstOrDefault(),
                    context.UserWorkspaces.Any(member => member.WorkspaceId == board.WorkspaceId && member.UserId == userId),
                    board.Workspace.UserId == userId,
                    board.Retrospective.ParentBoardId))
                .FirstOrDefaultAsync();

        public Task<WorkspaceAccessFacts?> GetWorkspaceAccessAsync(Guid workspaceId, string userId) =>
            context.Workspaces
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(workspace => workspace.Id == workspaceId)
                .Select(workspace => new WorkspaceAccessFacts(
                    workspace.Id,
                    workspace.UserId == userId,
                    context.UserWorkspaces.Any(member => member.WorkspaceId == workspace.Id && member.UserId == userId)))
                .FirstOrDefaultAsync();

        /// <summary>
        /// The owning board of each ID, as the spec's Definitions give it: a card's board is its list's board, or for
        /// a backlog card its issue type's board; checklists, comments and attachments use their card; checklist
        /// items use their checklist's card; links use their source card.
        /// </summary>
        private IQueryable<Owner> Owners(ResourceKind kind, List<Guid> ids) => kind switch
        {
            ResourceKind.Board => context.Boards.IgnoreQueryFilters()
                .Where(board => ids.Contains(board.Id))
                .Select(board => new Owner(board.Id, board.Id)),
            ResourceKind.List => context.BoardLists.IgnoreQueryFilters()
                .Where(list => ids.Contains(list.Id))
                .Select(list => new Owner(list.Id, list.BoardId)),
            ResourceKind.Label => context.Labels.IgnoreQueryFilters()
                .Where(label => ids.Contains(label.Id))
                .Select(label => new Owner(label.Id, label.BoardId)),
            ResourceKind.IssueType => context.IssueTypes.IgnoreQueryFilters()
                .Where(issueType => ids.Contains(issueType.Id))
                .Select(issueType => new Owner(issueType.Id, issueType.BoardId)),
            ResourceKind.Sprint => context.Sprints.IgnoreQueryFilters()
                .Where(sprint => ids.Contains(sprint.Id))
                .Select(sprint => new Owner(sprint.Id, sprint.BoardId)),
            ResourceKind.Card => context.Cards.IgnoreQueryFilters()
                .Where(card => ids.Contains(card.Id))
                .Select(card => new Owner(card.Id,
                    card.BoardListId != null ? (Guid?)card.BoardList.BoardId : (Guid?)card.IssueType.BoardId)),
            ResourceKind.CheckList => context.CheckLists.IgnoreQueryFilters()
                .Where(checkList => ids.Contains(checkList.Id))
                .Select(checkList => new Owner(checkList.Id,
                    checkList.Card.BoardListId != null
                        ? (Guid?)checkList.Card.BoardList.BoardId
                        : (Guid?)checkList.Card.IssueType.BoardId)),
            ResourceKind.CheckListItem => context.CheckListItems.IgnoreQueryFilters()
                .Where(item => ids.Contains(item.Id))
                .Select(item => new Owner(item.Id,
                    item.CheckList.Card.BoardListId != null
                        ? (Guid?)item.CheckList.Card.BoardList.BoardId
                        : (Guid?)item.CheckList.Card.IssueType.BoardId)),
            ResourceKind.Comment => context.Comments.IgnoreQueryFilters()
                .Where(comment => ids.Contains(comment.Id))
                .Select(comment => new Owner(comment.Id,
                    comment.Card.BoardListId != null
                        ? (Guid?)comment.Card.BoardList.BoardId
                        : (Guid?)comment.Card.IssueType.BoardId)),
            ResourceKind.Attachment => context.Attachments.IgnoreQueryFilters()
                .Where(attachment => ids.Contains(attachment.Id))
                .Select(attachment => new Owner(attachment.Id,
                    attachment.Card.BoardListId != null
                        ? (Guid?)attachment.Card.BoardList.BoardId
                        : (Guid?)attachment.Card.IssueType.BoardId)),
            ResourceKind.Link => context.Links.IgnoreQueryFilters()
                .Where(link => ids.Contains(link.Id))
                .Select(link => new Owner(link.Id,
                    link.SourceCard.BoardListId != null
                        ? (Guid?)link.SourceCard.BoardList.BoardId
                        : (Guid?)link.SourceCard.IssueType.BoardId)),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind,
                "A workspace is not a board item; read its facts with GetWorkspaceAccessAsync."),
        };

        private sealed record Owner(Guid Id, Guid? BoardId);
    }
}
