using Harmony.Domain.Enums;
using Shouldly;
using Xunit;
using static Harmony.Application.UnitTests.Mapping.MappingSamples;

namespace Harmony.Application.UnitTests.Mapping
{
    /// <summary>
    /// The pre-change output of each Application mapping in use (spec #46, FR-404): every source member holds a
    /// distinct value, and every destination member is asserted. Nested objects are checked by identity here and
    /// in full by their own mapping's test. Committed passing against AutoMapper before it was replaced.
    /// </summary>
    [Trait("Requirement", "FR-404")]
    public class ManagementMappingOutputTests
    {
        [Fact]
        public void Map_WorkspaceToWorkspaceDto_AllMembersMatchPreChangeOutput()
        {
            var dto = MapperUnderTest.ToWorkspaceDto(Workspace());

            dto.ShouldSatisfyAllConditions(
                () => dto.Id.ShouldBe(G(110)),
                () => dto.Name.ShouldBe("Workspace name"),
                () => dto.Description.ShouldBe("Workspace description"),
                () => dto.IsPublic.ShouldBeTrue(),
                () => dto.Boards.Select(board => board.Id).ShouldBe([G(10)]));
        }

        [Fact]
        public void Map_BoardToBoardDto_AllMembersMatchPreChangeOutput()
        {
            var dto = MapperUnderTest.ToBoardDto(Board());

            dto.ShouldSatisfyAllConditions(
                () => dto.Id.ShouldBe(G(10)),
                () => dto.Title.ShouldBe("Board title"),
                () => dto.Description.ShouldBe("Board description"),
                () => dto.UserId.ShouldBe("board-user"),
                () => dto.WorkspaceId.ShouldBe(G(11)),
                () => dto.Visibility.ShouldBe(BoardVisibility.Public),
                () => dto.Type.ShouldBe(BoardType.Scrum),
                () => dto.Key.ShouldBe("HAR"),
                () => dto.Lists.Select(list => list.Id).ShouldBe([G(3)]));
        }

        [Fact]
        public void Map_BoardToGetBoardResponse_AllMembersMatchPreChangeOutput()
        {
            var response = MapperUnderTest.ToGetBoardResponse(Board());

            response.ShouldSatisfyAllConditions(
                () => response.Title.ShouldBe("Board title"),
                () => response.Description.ShouldBe("Board description"),
                () => response.Key.ShouldBe("HAR"),
                () => response.UserId.ShouldBe("board-user"),
                () => response.WorkspaceId.ShouldBe(G(11)),
                () => response.Lists.Select(list => list.Id).ShouldBe([G(3)]),
                () => response.Type.ShouldBe(BoardType.Scrum),
                () => response.ActiveSprints.ShouldBeEmpty(),
                () => response.SelectedSprint.ShouldBeNull(),
                () => response.IssueTypes.Select(issueType => issueType.Id).ShouldBe([G(40)]));
        }

        [Fact]
        public void Map_BoardToGetWorkspaceBoardResponse_AllMembersMatchPreChangeOutput()
        {
            var response = MapperUnderTest.ToGetWorkspaceBoardResponse(Board());

            response.ShouldSatisfyAllConditions(
                () => response.Id.ShouldBe(G(10)),
                () => response.Title.ShouldBe("Board title"),
                () => response.Description.ShouldBe("Board description"),
                () => response.Visibility.ShouldBe(BoardVisibility.Public),
                () => response.Lists.Select(list => list.Id).ShouldBe([G(3)]),
                () => response.TotalUsers.ShouldBe(3),
                () => response.TotalItems.ShouldBe(1),
                () => response.TotalItemsCompleted.ShouldBe(1));
        }

        [Fact]
        public void Map_BoardListToBoardListDto_AllMembersMatchPreChangeOutput()
        {
            var dto = MapperUnderTest.ToBoardListDto(BoardList());

            dto.ShouldSatisfyAllConditions(
                () => dto.Id.ShouldBe(G(2)),
                () => dto.Title.ShouldBe("List title"),
                () => dto.Position.ShouldBe((short)5),
                () => dto.Cards.Select(card => card.Id).ShouldBe([G(22)]),
                () => dto.Status.ShouldBe(BoardListStatus.Archived),
                () => dto.TitleEditing.ShouldBeFalse(),
                () => dto.CardStatus.ShouldBe(BoardListCardStatus.DONE));
        }

        [Fact]
        public void Map_BoardListToGetBoardListResponse_AllMembersMatchPreChangeOutput()
        {
            var response = MapperUnderTest.ToGetBoardListResponse(BoardList());

            response.ShouldSatisfyAllConditions(
                () => response.Id.ShouldBe(G(2)),
                () => response.Title.ShouldBe("List title"),
                () => response.Position.ShouldBe((short)5),
                () => response.CardStatus.ShouldBe(BoardListCardStatus.DONE));
        }

        [Fact]
        public void Map_CardToCardDto_AllMembersMatchPreChangeOutput()
        {
            var dto = MapperUnderTest.ToCardDto(Card());

            dto.ShouldSatisfyAllConditions(
                () => dto.Id.ShouldBe(G(1)),
                () => dto.Title.ShouldBe("Card title"),
                () => dto.Description.ShouldBe("Card description"),
                () => dto.BoardKey.ShouldBeNull(),
                () => dto.BoardListId.ShouldBe(G(2)),
                () => dto.BoardList.ShouldBe("List title"),
                () => dto.Completed.ShouldBe(true),
                () => dto.Position.ShouldBe((short)3),
                () => dto.TotalItems.ShouldBe(3),
                () => dto.TotalItemsCompleted.ShouldBe(2),
                () => dto.TotalAttachments.ShouldBe(1),
                () => dto.Labels.Select(label => (label.Id, label.Title, label.Colour, label.IsChecked))
                    .ShouldBe([(G(30), "Label title", "#123456", false)]),
                () => dto.StartDate.ShouldBe(D(1)),
                () => dto.DueDate.ShouldBe(D(2)),
                () => dto.DueDateReminderType.ShouldBe(DueDateReminderType.OneHourBefore),
                () => dto.ReminderDate.ShouldBe(D(3)),
                () => dto.Members.Select(member => member.Id).ShouldBe(["member-user"]),
                () => dto.SerialNumber.ShouldBe(42),
                () => dto.Status.ShouldBe(CardStatus.Backlog),
                () => dto.IssueType.Id.ShouldBe(G(40)),
                () => dto.Sprint.Id.ShouldBe(G(50)),
                () => dto.IsUpdating.ShouldBeFalse(),
                () => dto.TotalComments.ShouldBe(4),
                () => dto.TotalChildren.ShouldBe(5),
                () => dto.ParentCardId.ShouldBe(G(9)),
                () => dto.StoryPoints.ShouldBe((short)8),
                () => dto.Links.Select(link => link.Id).ShouldBe([G(60)]),
                () => dto.Hidden.ShouldBeFalse());
        }

        [Fact]
        public void Map_CheckListToCheckListDto_AllMembersMatchPreChangeOutput()
        {
            var dto = MapperUnderTest.ToCheckListDto(CheckList());

            dto.ShouldSatisfyAllConditions(
                () => dto.Id.ShouldBe(G(80)),
                () => dto.Title.ShouldBe("Checklist title"),
                () => dto.CardId.ShouldBe(G(1)),
                () => dto.Items.Select(item => item.Id).ShouldBe([G(81), G(82), G(83)]),
                () => dto.Position.ShouldBe((byte)4));
        }

        [Fact]
        public void Map_CheckListItemToCheckListItemDto_AllMembersMatchPreChangeOutput()
        {
            var dto = MapperUnderTest.ToCheckListItemDto(CheckListItem());

            dto.ShouldSatisfyAllConditions(
                () => dto.Id.ShouldBe(G(81)),
                () => dto.Description.ShouldBe("Item description"),
                () => dto.CheckListId.ShouldBe(G(80)),
                () => dto.IsChecked.ShouldBeTrue(),
                () => dto.Position.ShouldBe((byte)6),
                () => dto.DueDate.ShouldBe(D(9)));
        }

        [Fact]
        public void Map_CardToLoadCardResponse_AllMembersMatchPreChangeOutput()
        {
            var response = MapperUnderTest.ToLoadCardResponse(Card());

            response.ShouldSatisfyAllConditions(
                () => response.Id.ShouldBe(G(1)),
                () => response.Title.ShouldBe("Card title"),
                () => response.BoardId.ShouldBe(G(41)),
                () => response.BoardType.ShouldBe(BoardType.Scrum),
                () => response.BoardTitle.ShouldBe("Issue type board title"),
                () => response.Description.ShouldBe("Card description"),
                () => response.SerialNumber.ShouldBe(42),
                () => response.UserId.ShouldBe("card-user"),
                () => response.BoardList.Id.ShouldBe(G(2)),
                () => response.Status.ShouldBe(CardStatus.Backlog),
                () => response.CheckLists.Select(checkList => checkList.Id).ShouldBe([G(80)]),
                () => response.Attachments.Select(attachment => attachment.Id).ShouldBe([G(90)]),
                () => response.StartDate.ShouldBe(D(1)),
                () => response.DueDate.ShouldBe(D(2)),
                () => response.DueDateReminderType.ShouldBe(DueDateReminderType.OneHourBefore),
                () => response.ReminderDate.ShouldBe(D(3)),
                () => response.Members.Select(member => member.Id).ShouldBe(["member-user"]),
                () => response.Labels.Select(label => (label.Id, label.Title, label.Colour, label.IsChecked))
                    .ShouldBe([(G(30), "Label title", "#123456", false)]),
                () => response.Sprint.Id.ShouldBe(G(50)),
                () => response.StoryPoints.ShouldBe((short)8),
                () => response.IssueType.Id.ShouldBe(G(40)),
                () => response.Children.Select(child => child.Id)
                    .ShouldBe([G(200), G(201), G(202), G(203), G(204)]),
                () => response.IsChild.ShouldBeTrue(),
                () => response.IssueTypes.ShouldBeNull(),
                () => response.BoardLists.ShouldBeNull(),
                () => response.Links.Select(link => link.Id).ShouldBe([G(60)]));
        }

        [Fact]
        public void Map_LabelToLabelDto_AllMembersMatchPreChangeOutput()
        {
            var dto = MapperUnderTest.ToLabelDto(Label());

            dto.ShouldSatisfyAllConditions(
                () => dto.Id.ShouldBe(G(30)),
                () => dto.Title.ShouldBe("Label title"),
                () => dto.Colour.ShouldBe("#123456"),
                () => dto.IsChecked.ShouldBeFalse());
        }

        [Fact]
        public void Map_CardLabelToLabelDto_AllMembersMatchPreChangeOutput()
        {
            var dto = MapperUnderTest.ToLabelDto(CardLabel());

            dto.ShouldSatisfyAllConditions(
                () => dto.Id.ShouldBe(Guid.Empty),
                () => dto.Title.ShouldBe("Label title"),
                () => dto.Colour.ShouldBeNull(),
                () => dto.IsChecked.ShouldBeFalse());
        }

        [Fact]
        public void Map_AttachmentToAttachmentDto_AllMembersMatchPreChangeOutput()
        {
            var dto = MapperUnderTest.ToAttachmentDto(Attachment());

            dto.ShouldSatisfyAllConditions(
                () => dto.Id.ShouldBe(G(90)),
                () => dto.FileName.ShouldBe("4f2a-report.pdf"),
                () => dto.OriginalFileName.ShouldBe("report.pdf"),
                () => dto.Type.ShouldBe(AttachmentType.CardDocument),
                () => dto.Url.ShouldBe("files/Cards/Documents/4f2a-report.pdf"),
                () => dto.DateCreated.ShouldBe(D(14)));
        }

        [Fact]
        public void Map_UserCardToCardMemberDto_AllMembersMatchPreChangeOutput()
        {
            var dto = MapperUnderTest.ToCardMemberDto(UserCard());

            dto.ShouldSatisfyAllConditions(
                () => dto.Id.ShouldBe("member-user"),
                () => dto.FirstName.ShouldBeNull(),
                () => dto.LastName.ShouldBeNull(),
                () => dto.UserName.ShouldBeNull(),
                () => dto.ProfilePicture.ShouldBeNull(),
                () => dto.FullName.ShouldBe(" "));
        }

        [Fact]
        public void Map_UserResponseToCardMemberDto_AllMembersMatchPreChangeOutput()
        {
            var dto = MapperUnderTest.ToCardMemberDto(UserResponse());

            dto.ShouldSatisfyAllConditions(
                () => dto.Id.ShouldBe("user-id"),
                () => dto.FirstName.ShouldBe("First"),
                () => dto.LastName.ShouldBe("Last"),
                () => dto.UserName.ShouldBe("user.name"),
                () => dto.ProfilePicture.ShouldBe("pictures/user.png"),
                () => dto.FullName.ShouldBe("First Last"));
        }

        [Fact]
        public void Map_UpdateListsPositionsCommandToUpdateListsPositionsResponse_AllMembersMatchPreChangeOutput()
        {
            var command = UpdateListsPositionsCommand();

            var response = MapperUnderTest.ToUpdateListsPositionsResponse(command);

            response.ShouldSatisfyAllConditions(
                () => response.BoardId.ShouldBe(G(100)),
                () => response.ListPositions.ShouldBe(new Dictionary<Guid, short> { [G(101)] = 1, [G(102)] = 2 }),
                () => response.ListPositions.ShouldNotBeSameAs(command.ListPositions));
        }

        [Fact]
        public void Map_IssueTypeToIssueTypeDto_AllMembersMatchPreChangeOutput()
        {
            var dto = MapperUnderTest.ToIssueTypeDto(IssueType());

            dto.ShouldSatisfyAllConditions(
                () => dto.Id.ShouldBe(G(40)),
                () => dto.Summary.ShouldBe("Issue type summary"));
        }

        [Fact]
        public void Map_SprintToSprintDto_AllMembersMatchPreChangeOutput()
        {
            var dto = MapperUnderTest.ToSprintDto(Sprint()).ShouldNotBeNull();

            dto.ShouldSatisfyAllConditions(
                () => dto.Id.ShouldBe(G(50)),
                () => dto.Name.ShouldBe("Sprint name"),
                () => dto.Goal.ShouldBe("Sprint goal"),
                () => dto.Board.Id.ShouldBe(G(20)),
                () => dto.StartDate.ShouldBe(D(17)),
                () => dto.EndDate.ShouldBe(D(18)),
                () => dto.Status.ShouldBe(SprintStatus.Active),
                () => dto.Retrospective.ShouldNotBeNull().Id.ShouldBe(G(70)));
        }

        [Fact]
        [Trait("Requirement", "FR-632")]
        public void ToSprintDto_CompletedSprint_CopiesDateCompleted()
        {
            var sprint = Sprint();
            sprint.Status = SprintStatus.Completed;
            sprint.DateCompleted = D(29);

            var dto = MapperUnderTest.ToSprintDto(sprint).ShouldNotBeNull();

            dto.DateCompleted.ShouldBe(D(29));
        }

        [Fact]
        public void Map_RetrospectiveToRetrospectiveDto_AllMembersMatchPreChangeOutput()
        {
            var dto = MapperUnderTest.ToRetrospectiveDto(Retrospective());

            dto.ShouldSatisfyAllConditions(
                () => dto.Id.ShouldBe(G(70)),
                () => dto.Name.ShouldBe("Retrospective name"),
                () => dto.BoardId.ShouldBe(G(71)),
                () => dto.ParentBoardId.ShouldBe(G(72)));
        }

        [Fact]
        public void Map_LinkToLinkDetailsDto_AllMembersMatchPreChangeOutput()
        {
            var dto = MapperUnderTest.ToLinkDetailsDto(Link());

            dto.ShouldSatisfyAllConditions(
                () => dto.Id.ShouldBe(G(60)),
                () => dto.SourceCardBoard.ShouldBeNull(),
                () => dto.SourceCardId.ShouldBe(G(61)),
                () => dto.SourceCardTitle.ShouldBe("Source card title"),
                () => dto.SourceCardSerialKey.ShouldBeNull(),
                () => dto.TargetCardBoard.ShouldBeNull(),
                () => dto.TargetCardId.ShouldBe(G(62)),
                () => dto.TargetCardTitle.ShouldBeNull(),
                () => dto.TargetCardSerialKey.ShouldBeNull(),
                () => dto.UserId.ShouldBe("link-user"),
                () => dto.Type.ShouldBe(LinkType.Blocks),
                () => dto.DateCreated.ShouldBe(D(27)));
        }

        [Fact]
        public void Map_CardInCyclicGraph_MapsEachSourceOnceAndKeepsTheCycle()
        {
            // Card -> Sprint -> Board -> Lists -> Cards -> the same card, as EF Core fix-up builds it.
            var board = BoardLite();
            var list = ListLite();
            list.Board = board;
            board.Lists = [list];
            var card = CardLite();
            card.BoardList = list;
            card.Sprint = new Domain.Entities.Sprint { Id = G(51), Board = board };
            list.Cards = [card];

            var dto = MapperUnderTest.ToCardDto(card);

            dto.Sprint.Board.Lists.ShouldHaveSingleItem().Cards.ShouldHaveSingleItem().ShouldBeSameAs(dto);
        }
    }
}
