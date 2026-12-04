using System.Collections;
using Harmony.Application.Features.Lists.Commands.UpdateListsPositions;
using Harmony.Domain.Enums;
using Shouldly;
using Xunit;
using static Harmony.Application.UnitTests.Mapping.MappingSamples;

namespace Harmony.Application.UnitTests.Mapping
{
    /// <summary>
    /// What the Application mappings produce when part of the source is null (spec #46): a null collection becomes an
    /// empty one (FR-405), and a null nested object gives the pre-change value without throwing (FR-406).
    /// Committed passing against AutoMapper before it was replaced.
    /// </summary>
    public class NullSourceMappingTests
    {
        private static readonly Dictionary<string, Func<object?>> CollectionCases = new()
        {
            ["Workspace.Boards -> WorkspaceDto.Boards"] = () =>
                MapperUnderTest.ToWorkspaceDto(With(Workspace(), source => source.Boards = null)).Boards,
            ["Board.Lists -> BoardDto.Lists"] = () =>
                MapperUnderTest.ToBoardDto(With(Board(), source => source.Lists = null)).Lists,
            ["Board.Lists -> GetBoardResponse.Lists"] = () =>
                MapperUnderTest.ToGetBoardResponse(With(Board(), source => source.Lists = null)).Lists,
            ["Board.IssueTypes -> GetBoardResponse.IssueTypes"] = () =>
                MapperUnderTest.ToGetBoardResponse(With(Board(), source => source.IssueTypes = null)).IssueTypes,
            ["Board.Lists -> GetWorkspaceBoardResponse.Lists"] = () =>
                MapperUnderTest.ToGetWorkspaceBoardResponse(With(Board(), source => source.Lists = null)).Lists,
            ["BoardList.Cards -> BoardListDto.Cards"] = () =>
                MapperUnderTest.ToBoardListDto(With(BoardList(), source => source.Cards = null)).Cards,
            ["Card.Labels -> CardDto.Labels"] = () =>
                MapperUnderTest.ToCardDto(With(Card(), source => source.Labels = null)).Labels,
            ["Card.Members -> CardDto.Members"] = () =>
                MapperUnderTest.ToCardDto(With(Card(), source => source.Members = null)).Members,
            ["Card.Links -> CardDto.Links"] = () =>
                MapperUnderTest.ToCardDto(With(Card(), source => source.Links = null)).Links,
            ["CheckList.Items -> CheckListDto.Items"] = () =>
                MapperUnderTest.ToCheckListDto(With(CheckList(), source => source.Items = null)).Items,
            ["Card.CheckLists -> LoadCardResponse.CheckLists"] = () =>
                MapperUnderTest.ToLoadCardResponse(With(Card(), source => source.CheckLists = null)).CheckLists,
            ["Card.Attachments -> LoadCardResponse.Attachments"] = () =>
                MapperUnderTest.ToLoadCardResponse(With(Card(), source => source.Attachments = null)).Attachments,
            ["Card.Members -> LoadCardResponse.Members"] = () =>
                MapperUnderTest.ToLoadCardResponse(With(Card(), source => source.Members = null)).Members,
            ["Card.Labels -> LoadCardResponse.Labels"] = () =>
                MapperUnderTest.ToLoadCardResponse(With(Card(), source => source.Labels = null)).Labels,
            ["Card.Children -> LoadCardResponse.Children"] = () =>
                MapperUnderTest.ToLoadCardResponse(With(Card(), source => source.Children = null)).Children,
            ["Card.Links -> LoadCardResponse.Links"] = () =>
                MapperUnderTest.ToLoadCardResponse(With(Card(), source => source.Links = null)).Links,
            ["UpdateListsPositionsCommand.ListPositions -> UpdateListsPositionsResponse.ListPositions"] = () =>
                MapperUnderTest.ToUpdateListsPositionsResponse(new UpdateListsPositionsCommand(G(100), null)).ListPositions,
        };

        private static readonly Dictionary<string, (Func<object?> Actual, object? Expected)> ChainCases = new()
        {
            ["CardDto.BoardList without BoardList"] =
                (() => MapperUnderTest.ToCardDto(With(Card(), source => source.BoardList = null)).BoardList, string.Empty),
            ["CardDto.Completed without BoardList"] =
                (() => MapperUnderTest.ToCardDto(With(Card(), source => source.BoardList = null)).Completed, null),
            ["CardDto.BoardListId without BoardListId"] =
                (() => MapperUnderTest.ToCardDto(With(Card(), source => source.BoardListId = null)).BoardListId, Guid.Empty),
            ["CardDto.TotalItems without CheckLists"] =
                (() => MapperUnderTest.ToCardDto(With(Card(), source => source.CheckLists = null)).TotalItems, 0),
            ["CardDto.TotalItemsCompleted without CheckLists"] =
                (() => MapperUnderTest.ToCardDto(With(Card(), source => source.CheckLists = null)).TotalItemsCompleted, 0),
            ["CardDto.TotalAttachments without Attachments"] =
                (() => MapperUnderTest.ToCardDto(With(Card(), source => source.Attachments = null)).TotalAttachments, 0),
            ["CardDto.TotalComments without Comments"] =
                (() => MapperUnderTest.ToCardDto(With(Card(), source => source.Comments = null)).TotalComments, 0),
            ["CardDto.TotalChildren without Children"] =
                (() => MapperUnderTest.ToCardDto(With(Card(), source => source.Children = null)).TotalChildren, 0),
            ["LoadCardResponse.BoardId without IssueType or BoardList"] =
                (() => MapperUnderTest.ToLoadCardResponse(WithoutIssueTypeOrBoardList()).BoardId, Guid.Empty),
            ["LoadCardResponse.BoardType without BoardList"] =
                (() => MapperUnderTest.ToLoadCardResponse(With(Card(), source => source.BoardList = null)).BoardType,
                    default(BoardType)),
            ["LoadCardResponse.BoardType without BoardList.Board"] =
                (() => MapperUnderTest.ToLoadCardResponse(With(Card(), source => source.BoardList.Board = null)).BoardType,
                    default(BoardType)),
            ["LoadCardResponse.BoardTitle without IssueType or BoardList"] =
                (() => MapperUnderTest.ToLoadCardResponse(WithoutIssueTypeOrBoardList()).BoardTitle, null),
            ["LoadCardResponse.BoardTitle without IssueType.Board"] =
                (() => MapperUnderTest.ToLoadCardResponse(With(Card(), source => source.IssueType.Board = null)).BoardTitle,
                    null),
            ["LoadCardResponse.BoardTitle without IssueType and BoardList.Board"] =
                (() => MapperUnderTest.ToLoadCardResponse(With(Card(), source =>
                {
                    source.IssueType = null;
                    source.BoardList.Board = null;
                })).BoardTitle, null),
            ["GetWorkspaceBoardResponse.TotalUsers without Users"] =
                (() => MapperUnderTest.ToGetWorkspaceBoardResponse(With(Board(), source => source.Users = null)).TotalUsers, 0),
            ["LabelDto.Title from CardLabel without Label"] =
                (() => MapperUnderTest.ToLabelDto(With(CardLabel(), source => source.Label = null)).Title, null),
            ["LinkDetailsDto.SourceCardTitle without SourceCard"] =
                (() => MapperUnderTest.ToLinkDetailsDto(With(Link(), source => source.SourceCard = null)).SourceCardTitle, null),
            ["RetrospectiveDto.ParentBoardId without ParentBoardId"] =
                (() => MapperUnderTest.ToRetrospectiveDto(With(Retrospective(), source => source.ParentBoardId = null))
                    .ParentBoardId, Guid.Empty),
        };

        public static readonly TheoryData<string> CollectionMembers = new(CollectionCases.Keys);

        public static readonly TheoryData<string> NullChains = new(ChainCases.Keys);

        [Fact]
        [Trait("Requirement", "FR-405")]
        public void Map_CardWithNullLabels_LabelsEmpty()
        {
            var card = Card();
            card.Labels = null;

            var dto = MapperUnderTest.ToCardDto(card);

            dto.Labels.ShouldNotBeNull().ShouldBeEmpty();
        }

        [Theory]
        [MemberData(nameof(CollectionMembers))]
        [Trait("Requirement", "FR-405")]
        public void Map_NullSourceCollection_DestinationEmpty(string collectionMember)
        {
            var destination = CollectionCases[collectionMember]();

            destination.ShouldBeAssignableTo<IEnumerable>().ShouldNotBeNull().Cast<object>().ShouldBeEmpty();
        }

        [Fact]
        [Trait("Requirement", "FR-406")]
        public void Map_CardWithoutBoardList_BoardListEmptyCompletedNull()
        {
            var card = Card();
            card.BoardList = null;

            var dto = MapperUnderTest.ToCardDto(card);

            dto.ShouldSatisfyAllConditions(
                () => dto.BoardList.ShouldBe(string.Empty),
                () => dto.Completed.ShouldBeNull());
        }

        [Theory]
        [MemberData(nameof(NullChains))]
        [Trait("Requirement", "FR-406")]
        public void Map_NullNestedSource_MemberHasPreChangeValue(string chain)
        {
            var (actual, expected) = ChainCases[chain];

            actual().ShouldBe(expected);
        }

        [Fact]
        [Trait("Requirement", "FR-404")]
        public void Map_NullSprint_ReturnsNull()
        {
            MapperUnderTest.ToSprintDto(null).ShouldBeNull();
        }

        private static Domain.Entities.Card WithoutIssueTypeOrBoardList() => With(Card(), source =>
        {
            source.IssueType = null;
            source.BoardList = null;
        });

        private static T With<T>(T source, Action<T> change)
        {
            change(source);
            return source;
        }
    }
}
