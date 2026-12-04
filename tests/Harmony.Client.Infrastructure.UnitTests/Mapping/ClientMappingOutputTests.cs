using System.Collections;
using Harmony.Application.DTO;
using Harmony.Application.Features.Cards.Queries.LoadCard;
using Harmony.Application.Features.Lists.Queries.GetBoardLists;
using Harmony.Application.Responses;
using Harmony.Domain.Enums;
using MudBlazor;
using Shouldly;
using Xunit;

namespace Harmony.Client.Infrastructure.UnitTests.Mapping
{
    /// <summary>
    /// The pre-change output of the client mappings (spec #46): every source member holds a distinct value and every
    /// destination member is asserted (FR-404), and a null source collection becomes an empty one (FR-405).
    /// Committed passing against AutoMapper before it was replaced.
    /// </summary>
    public class ClientMappingOutputTests
    {
        private static readonly Dictionary<string, Func<object?>> CollectionCases = new()
        {
            ["LoadCardResponse.CheckLists -> EditableCardModel.CheckLists"] = () =>
                MapperUnderTest.ToEditableCardModel(With(Card(), source => source.CheckLists = null)).CheckLists,
            ["LoadCardResponse.Attachments -> EditableCardModel.Attachments"] = () =>
                MapperUnderTest.ToEditableCardModel(With(Card(), source => source.Attachments = null)).Attachments,
            ["LoadCardResponse.Members -> EditableCardModel.Members"] = () =>
                MapperUnderTest.ToEditableCardModel(With(Card(), source => source.Members = null)).Members,
            ["LoadCardResponse.Labels -> EditableCardModel.Labels"] = () =>
                MapperUnderTest.ToEditableCardModel(With(Card(), source => source.Labels = null)).Labels,
            ["LoadCardResponse.Children -> EditableCardModel.Children"] = () =>
                MapperUnderTest.ToEditableCardModel(With(Card(), source => source.Children = null)).Children,
            ["LoadCardResponse.IssueTypes -> EditableCardModel.IssueTypes"] = () =>
                MapperUnderTest.ToEditableCardModel(With(Card(), source => source.IssueTypes = null)).IssueTypes,
            ["LoadCardResponse.BoardLists -> EditableCardModel.BoardLists"] = () =>
                MapperUnderTest.ToEditableCardModel(With(Card(), source => source.BoardLists = null)).BoardLists,
            ["LoadCardResponse.Links -> EditableCardModel.Links"] = () =>
                MapperUnderTest.ToEditableCardModel(With(Card(), source => source.Links = null)).Links,
            ["CheckListDto.Items -> EditableCheckListModel.Items"] = () =>
                MapperUnderTest.ToEditableCheckListModel(With(CheckList(), source => source.Items = null)).Items,
        };

        public static readonly TheoryData<string> CollectionMembers = new(CollectionCases.Keys);

        [Fact]
        [Trait("Requirement", "FR-404")]
        public void Map_LoadCardResponseToEditableCardModel_AllMembersMatchPreChangeOutput()
        {
            var source = Card();

            var model = MapperUnderTest.ToEditableCardModel(source);

            model.ShouldSatisfyAllConditions(
                () => model.Id.ShouldBe(G(1)),
                () => model.BoardId.ShouldBe(G(2)),
                () => model.BoardType.ShouldBe(BoardType.Scrum),
                () => model.BoardTitle.ShouldBe("Board title"),
                () => model.Title.ShouldBe("Card title"),
                () => model.Description.ShouldBe("Card description"),
                () => model.UserId.ShouldBe("card-user"),
                () => model.BoardList.Id.ShouldBe(G(3)),
                () => model.Status.ShouldBe(CardStatus.Backlog),
                () => model.SerialNumber.ShouldBe(42),
                () => model.CheckLists.Select(checkList => checkList.Id).ShouldBe([G(4)]),
                () => model.Attachments.Select(attachment => attachment.Id).ShouldBe([G(5)]),
                () => model.UploadingAttachment.ShouldBeFalse(),
                () => model.StartDate.ShouldBe(D(1)),
                () => model.DueDate.ShouldBe(D(2)),
                () => model.DueDateReminderType.ShouldBe(DueDateReminderType.OneHourBefore),
                () => model.Activities.ShouldBeEmpty(),
                () => model.Members.Select(member => member.Id).ShouldBe(["member-user"]),
                () => model.Labels.Select(label => label.Id).ShouldBe([G(6)]),
                () => model.Sprint.ShouldBeSameAs(source.Sprint),
                () => model.Comments.ShouldBeEmpty(),
                () => model.StoryPoints.ShouldBe((short)8),
                () => model.IssueType.ShouldBeSameAs(source.IssueType),
                () => model.Children.Select(child => child.Id).ShouldBe([G(8)]),
                () => model.IsChild.ShouldBeTrue(),
                () => model.IssueTypes.Select(issueType => issueType.Id).ShouldBe([G(9)]),
                () => model.BoardLists.Select(list => list.Id).ShouldBe([G(10)]),
                () => model.Links.Select(link => link.Id).ShouldBe([G(11)]));
        }

        [Fact]
        [Trait("Requirement", "FR-404")]
        [Trait("Requirement", "FR-405")]
        public void Map_LoadCardResponse_CopiesListsNotReferences()
        {
            var source = Card();

            var model = MapperUnderTest.ToEditableCardModel(source);

            model.ShouldSatisfyAllConditions(
                () => model.Attachments.ShouldNotBeSameAs(source.Attachments),
                () => model.Attachments.ShouldHaveSingleItem().ShouldBeSameAs(source.Attachments[0]),
                () => model.Members.ShouldNotBeSameAs(source.Members),
                () => model.Members.ShouldHaveSingleItem().ShouldBeSameAs(source.Members[0]),
                () => model.Labels.ShouldNotBeSameAs(source.Labels),
                () => model.Labels.ShouldHaveSingleItem().ShouldBeSameAs(source.Labels[0]),
                () => model.Children.ShouldNotBeSameAs(source.Children),
                () => model.Children.ShouldHaveSingleItem().ShouldBeSameAs(source.Children[0]),
                () => model.IssueTypes.ShouldNotBeSameAs(source.IssueTypes),
                () => model.IssueTypes.ShouldHaveSingleItem().ShouldBeSameAs(source.IssueTypes[0]),
                () => model.BoardLists.ShouldNotBeSameAs(source.BoardLists),
                () => model.BoardLists.ShouldHaveSingleItem().ShouldBeSameAs(source.BoardLists[0]),
                () => model.Links.ShouldNotBeSameAs(source.Links),
                () => model.Links.ShouldHaveSingleItem().ShouldBeSameAs(source.Links[0]));
        }

        [Fact]
        [Trait("Requirement", "FR-404")]
        public void Map_BoardListDtoToEditableBoardListModel_AllMembersMatchPreChangeOutput()
        {
            var model = MapperUnderTest.ToEditableBoardListModel(BoardList());

            model.ShouldSatisfyAllConditions(
                () => model.Id.ShouldBe(G(3)),
                () => model.Name.ShouldBeNull(),
                () => model.Position.ShouldBe((byte)5),
                () => model.NewCardName.ShouldBeNull(),
                () => model.NewTaskOpen.ShouldBeFalse(),
                () => model.Status.ShouldBe(BoardListStatus.Archived));
        }

        [Fact]
        [Trait("Requirement", "FR-404")]
        public void Map_CheckListDtoToEditableCheckListModel_AllMembersMatchPreChangeOutput()
        {
            var model = MapperUnderTest.ToEditableCheckListModel(CheckList());

            model.ShouldSatisfyAllConditions(
                () => model.Id.ShouldBe(G(4)),
                () => model.Title.ShouldBe("Checklist title"),
                () => model.CardId.ShouldBe(G(1)),
                () => model.Items.Select(item => (item.Id, item.IsChecked)).ShouldBe([(G(12), true), (G(13), false)]),
                () => model.Position.ShouldBe((byte)7),
                () => model.NewItem.ShouldBeNull(),
                () => model.TotalProgress.ShouldBe(50),
                () => model.ProgressColor.ShouldBe(Color.Info));
        }

        [Fact]
        [Trait("Requirement", "FR-404")]
        public void Map_CheckListItemDtoToEditableCheckListItemModel_AllMembersMatchPreChangeOutput()
        {
            var model = MapperUnderTest.ToEditableCheckListItemModel(CheckListItem());

            model.ShouldSatisfyAllConditions(
                () => model.Id.ShouldBe(G(12)),
                () => model.Description.ShouldBe("Item description"),
                () => model.CheckListId.ShouldBe(G(4)),
                () => model.IsChecked.ShouldBeTrue(),
                () => model.Position.ShouldBe((byte)9),
                () => model.DueDate.ShouldBe(D(3)),
                () => model.DatePicker.ShouldBeNull());
        }

        [Fact]
        [Trait("Requirement", "FR-404")]
        public void Map_UserResponseToUserModel_AllMembersMatchPreChangeOutput()
        {
            var user = new UserResponse
            {
                Id = "user-id",
                UserName = "user.name",
                FirstName = "First",
                LastName = "Last",
                Email = "user@example.com",
                IsActive = false,
                EmailConfirmed = true,
                PhoneNumber = "+30 210 000 0000",
                ProfilePicture = "pictures/user.png",
            };

            var model = MapperUnderTest.ToUserModel(user);

            model.ShouldSatisfyAllConditions(
                () => model.Id.ShouldBe("user-id"),
                () => model.UserName.ShouldBe("user.name"),
                () => model.FirstName.ShouldBe("First"),
                () => model.LastName.ShouldBe("Last"),
                () => model.Email.ShouldBe("user@example.com"),
                () => model.PhoneNumber.ShouldBe("+30 210 000 0000"),
                () => model.ProfilePicture.ShouldBe("pictures/user.png"));
        }

        [Theory]
        [MemberData(nameof(CollectionMembers))]
        [Trait("Requirement", "FR-405")]
        public void Map_NullSourceCollection_DestinationEmpty(string collectionMember)
        {
            var destination = CollectionCases[collectionMember]();

            destination.ShouldBeAssignableTo<IEnumerable>().ShouldNotBeNull().Cast<object>().ShouldBeEmpty();
        }

        private static Guid G(int n) => new($"00000000-0000-0000-0000-{n:D12}");

        private static DateTime D(int day) => new(2026, 3, day, 9, 30, 0, DateTimeKind.Utc);

        private static LoadCardResponse Card() => new()
        {
            Id = G(1),
            Title = "Card title",
            BoardId = G(2),
            BoardType = BoardType.Scrum,
            BoardTitle = "Board title",
            Description = "Card description",
            SerialNumber = 42,
            UserId = "card-user",
            BoardList = BoardList(),
            Status = CardStatus.Backlog,
            CheckLists = [CheckList()],
            Attachments = [new AttachmentDto { Id = G(5), FileName = "report.pdf" }],
            StartDate = D(1),
            DueDate = D(2),
            DueDateReminderType = DueDateReminderType.OneHourBefore,
            ReminderDate = D(4),
            Members = [new CardMemberDto { Id = "member-user" }],
            Labels = [new LabelDto { Id = G(6), Title = "Label title" }],
            Sprint = new SprintDto { Id = G(7), Name = "Sprint name" },
            StoryPoints = 8,
            IssueType = new IssueTypeDto { Id = G(14), Summary = "Issue type summary" },
            Children = [new CardDto { Id = G(8), Title = "Child card" }],
            IsChild = true,
            IssueTypes = [new IssueTypeDto { Id = G(9), Summary = "Bug" }],
            BoardLists = [new GetBoardListResponse { Id = G(10), Title = "Other list" }],
            Links = [new LinkDetailsDto { Id = G(11), SourceCardTitle = "Source card" }],
        };

        private static BoardListDto BoardList() => new()
        {
            Id = G(3),
            Title = "List title",
            Position = 5,
            Cards = [new CardDto { Id = G(15) }],
            Status = BoardListStatus.Archived,
            TitleEditing = true,
            CardStatus = BoardListCardStatus.DONE,
        };

        private static CheckListDto CheckList() => new()
        {
            Id = G(4),
            Title = "Checklist title",
            CardId = G(1),
            Items = [CheckListItem(), new CheckListItemDto { Id = G(13), IsChecked = false }],
            Position = 7,
        };

        private static CheckListItemDto CheckListItem() => new()
        {
            Id = G(12),
            Description = "Item description",
            CheckListId = G(4),
            IsChecked = true,
            Position = 9,
            DueDate = D(3),
        };

        private static T With<T>(T source, Action<T> change)
        {
            change(source);
            return source;
        }
    }
}
