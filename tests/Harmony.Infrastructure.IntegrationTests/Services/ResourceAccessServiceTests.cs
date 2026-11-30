using Harmony.Application.Authorization;
using Harmony.Domain.Enums;
using Harmony.Infrastructure.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace Harmony.Infrastructure.IntegrationTests.Services
{
    /// <summary>
    /// The authorization step's data access (plan #27, T3): the owning board of each kind of board item, worked out
    /// from the stored data, and the stored facts that decide a user's access to a board or workspace.
    /// </summary>
    public class ResourceAccessServiceTests(RelationalDatabaseFixture databases) : IClassFixture<RelationalDatabaseFixture>
    {
        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-206")]
        public async Task GetOwningBoard_EachKind_ReturnsItsBoard(RelationalProvider provider)
        {
            var start = await NewBoardAsync(provider);
            var (data, user, board) = (start.Data, start.User, start.Board);
            var otherBoard = await data.BoardAsync(start.Workspace, user);
            await data.ListAsync(otherBoard, user);
            await data.IssueTypeAsync(otherBoard);

            var card = await data.CardAsync(user, list: start.List);
            var backlogCard = await data.CardAsync(user, issueType: start.IssueType);
            var childCard = await data.CardAsync(user, list: start.List, issueType: start.IssueType, parent: card);
            var backlogCheckList = await data.CheckListAsync(backlogCard, user, items: 1, checkedItems: 0);
            var comment = await data.CommentAsync(card, user);
            var attachment = await data.AttachmentAsync(card, user);
            var link = await data.LinkAsync(card, await data.CardAsync(user, list: start.List), user);
            var label = await data.LabelAsync(board);
            var sprint = await data.SprintAsync(board);

            await using var services = new ServiceFactory(start.Database);
            var backlogItemId = await services.Context.CheckListItems
                .Where(item => item.CheckListId == backlogCheckList.Id).Select(item => item.Id).SingleAsync(TestContext.Current.CancellationToken);

            (ResourceKind Kind, Guid Id, string What)[] cases =
            [
                (ResourceKind.Board, board.Id, "board"),
                (ResourceKind.List, start.List.Id, "list"),
                (ResourceKind.Card, card.Id, "card on a list"),
                (ResourceKind.Card, backlogCard.Id, "backlog card"),
                (ResourceKind.Card, childCard.Id, "child card"),
                (ResourceKind.CheckList, backlogCheckList.Id, "checklist on a backlog card"),
                (ResourceKind.CheckListItem, backlogItemId, "checklist item on a backlog card"),
                (ResourceKind.Comment, comment.Id, "comment"),
                (ResourceKind.Attachment, attachment.Id, "attachment"),
                (ResourceKind.Link, link.Id, "link (its source card)"),
                (ResourceKind.Label, label.Id, "label"),
                (ResourceKind.IssueType, start.IssueType.Id, "issue type"),
                (ResourceKind.Sprint, sprint.Id, "sprint"),
            ];

            foreach (var (kind, id, what) in cases)
            {
                (await services.ResourceAccessService.GetOwningBoardAsync(kind, id)).ShouldBe(board.Id, what);
            }
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-203")]
        [Trait("Requirement", "FR-206")]
        public async Task GetOwningBoard_UnknownId_ReturnsNull(RelationalProvider provider)
        {
            var start = await NewBoardAsync(provider);
            await using var services = new ServiceFactory(start.Database);

            foreach (var kind in Enum.GetValues<ResourceKind>().Where(kind => kind != ResourceKind.Workspace))
            {
                (await services.ResourceAccessService.GetOwningBoardAsync(kind, Guid.NewGuid())).ShouldBeNull(kind.ToString());
            }
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-206")]
        [Trait("Requirement", "FR-207")]
        public async Task GetOwningBoards_ManyCards_MapsEachIdAndOmitsUnknown(RelationalProvider provider)
        {
            var start = await NewBoardAsync(provider);
            var otherBoard = await start.Data.BoardAsync(start.Workspace, start.User);
            var otherList = await start.Data.ListAsync(otherBoard, start.User);
            var onBoard = await start.Data.CardAsync(start.User, list: start.List);
            var inBacklog = await start.Data.CardAsync(start.User, issueType: start.IssueType);
            var onOtherBoard = await start.Data.CardAsync(start.User, list: otherList);
            var unknown = Guid.NewGuid();

            await using var services = new ServiceFactory(start.Database);
            var owners = await services.ResourceAccessService.GetOwningBoardsAsync(ResourceKind.Card,
                [onBoard.Id, inBacklog.Id, onOtherBoard.Id, unknown]);

            owners.Count.ShouldBe(3);
            owners[onBoard.Id].ShouldBe(start.Board.Id);
            owners[inBacklog.Id].ShouldBe(start.Board.Id);
            owners[onOtherBoard.Id].ShouldBe(otherBoard.Id);
            owners.ContainsKey(unknown).ShouldBeFalse();
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-209")]
        public async Task GetBoardAccess_RetrospectiveBoard_ReturnsParentBoardId(RelationalProvider provider)
        {
            var start = await NewBoardAsync(provider);
            var retrospectiveBoard = await start.Data.RetrospectiveBoardAsync(start.Board, start.User);

            await using var services = new ServiceFactory(start.Database);
            var facts = await services.ResourceAccessService.GetBoardAccessAsync(retrospectiveBoard.Id, start.User.Id);
            var parentFacts = await services.ResourceAccessService.GetBoardAccessAsync(start.Board.Id, start.User.Id);

            facts.ShouldNotBeNull().BoardId.ShouldBe(retrospectiveBoard.Id);
            facts.ParentBoardId.ShouldBe(start.Board.Id);
            parentFacts.ShouldNotBeNull().ParentBoardId.ShouldBeNull();
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-206")]
        public async Task GetBoardAccess_InactiveWorkspace_StillResolves(RelationalProvider provider)
        {
            var start = await NewBoardAsync(provider);
            var inactive = await start.Data.WorkspaceAsync(start.User, WorkspaceStatus.Archived);
            var board = await start.Data.BoardAsync(inactive, start.User, BoardVisibility.Private);
            var list = await start.Data.ListAsync(board, start.User);
            var card = await start.Data.CardAsync(start.User, list: list);

            await using var services = new ServiceFactory(start.Database);

            (await services.ResourceAccessService.GetOwningBoardAsync(ResourceKind.Card, card.Id)).ShouldBe(board.Id);
            var facts = (await services.ResourceAccessService.GetBoardAccessAsync(board.Id, start.User.Id)).ShouldNotBeNull();
            facts.WorkspaceId.ShouldBe(inactive.Id);
            facts.IsWorkspaceCreator.ShouldBeTrue();
            (await services.ResourceAccessService.GetWorkspaceAccessAsync(inactive.Id, start.User.Id)).ShouldNotBeNull();
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-204")]
        [Trait("Requirement", "FR-205")]
        public async Task GetBoardAccess_MemberAndWorkspaceFacts_AreRead(RelationalProvider provider)
        {
            var start = await NewBoardAsync(provider);
            var board = await start.Data.BoardAsync(start.Workspace, start.User, BoardVisibility.Public);
            var observer = await start.Data.UserAsync();
            await start.Data.BoardMemberAsync(board, observer, UserBoardAccess.Observer);
            var insider = await start.Data.UserAsync();
            await start.Data.WorkspaceMemberAsync(start.Workspace, insider);
            var outsider = await start.Data.UserAsync();

            await using var services = new ServiceFactory(start.Database);
            var access = services.ResourceAccessService;

            (await access.GetBoardAccessAsync(board.Id, observer.Id)).ShouldBe(
                new BoardAccessFacts(board.Id, start.Workspace.Id, BoardVisibility.Public, UserBoardAccess.Observer,
                    IsWorkspaceMember: false, IsWorkspaceCreator: false, ParentBoardId: null));
            (await access.GetBoardAccessAsync(board.Id, insider.Id)).ShouldBe(
                new BoardAccessFacts(board.Id, start.Workspace.Id, BoardVisibility.Public, Role: null,
                    IsWorkspaceMember: true, IsWorkspaceCreator: false, ParentBoardId: null));
            (await access.GetBoardAccessAsync(board.Id, start.User.Id)).ShouldBe(
                new BoardAccessFacts(board.Id, start.Workspace.Id, BoardVisibility.Public, Role: null,
                    IsWorkspaceMember: false, IsWorkspaceCreator: true, ParentBoardId: null));
            (await access.GetBoardAccessAsync(board.Id, outsider.Id)).ShouldBe(
                new BoardAccessFacts(board.Id, start.Workspace.Id, BoardVisibility.Public, Role: null,
                    IsWorkspaceMember: false, IsWorkspaceCreator: false, ParentBoardId: null));
            (await access.GetBoardAccessAsync(Guid.NewGuid(), observer.Id)).ShouldBeNull();
        }

        [Theory]
        [BothProviders]
        [Trait("Requirement", "FR-201")]
        [Trait("Requirement", "FR-230")]
        public async Task GetWorkspaceAccess_CreatorAndMember_AreRead(RelationalProvider provider)
        {
            var start = await NewBoardAsync(provider);
            var member = await start.Data.UserAsync();
            await start.Data.WorkspaceMemberAsync(start.Workspace, member);
            var outsider = await start.Data.UserAsync();

            await using var services = new ServiceFactory(start.Database);
            var access = services.ResourceAccessService;

            (await access.GetWorkspaceAccessAsync(start.Workspace.Id, start.User.Id))
                .ShouldBe(new WorkspaceAccessFacts(start.Workspace.Id, IsCreator: true, IsMember: false));
            (await access.GetWorkspaceAccessAsync(start.Workspace.Id, member.Id))
                .ShouldBe(new WorkspaceAccessFacts(start.Workspace.Id, IsCreator: false, IsMember: true));
            (await access.GetWorkspaceAccessAsync(start.Workspace.Id, outsider.Id))
                .ShouldBe(new WorkspaceAccessFacts(start.Workspace.Id, IsCreator: false, IsMember: false));
            (await access.GetWorkspaceAccessAsync(Guid.NewGuid(), member.Id)).ShouldBeNull();
        }

        /// <summary>
        /// The start board is workspace-visible, in a workspace that the start user owns but is not a member of.
        /// </summary>
        private async Task<TestBoard> NewBoardAsync(RelationalProvider provider) =>
            await TestBoard.CreateAsync(await databases.GetAsync(provider));
    }
}
