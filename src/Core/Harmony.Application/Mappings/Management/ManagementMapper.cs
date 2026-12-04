using Harmony.Application.DTO;
using Harmony.Application.Extensions;
using Harmony.Application.Features.Boards.Queries.Get;
using Harmony.Application.Features.Cards.Queries.LoadCard;
using Harmony.Application.Features.Lists.Commands.UpdateListsPositions;
using Harmony.Application.Features.Lists.Queries.GetBoardLists;
using Harmony.Application.Features.Workspaces.Queries.GetWorkspaceBoards;
using Harmony.Application.Responses;
using Harmony.Domain.Entities;
using Harmony.Domain.Enums;
using Riok.Mapperly.Abstractions;
using Riok.Mapperly.Abstractions.ReferenceHandling;

namespace Harmony.Application.Mappings.Management
{
    /// <summary>
    /// Maps the workspace, board, list and card entities to their DTOs and responses (Mapperly, source-generated).
    /// It keeps AutoMapper's output (spec #46, FR-404 to FR-407):
    /// <list type="bullet">
    /// <item>A null source collection becomes an empty one, through the null-safe list methods at the end.</item>
    /// <item>Every custom rule returns the member's default, or the rule's own substitute, when a link of its chain is null.</item>
    /// <item><c>Card → Sprint → Board → Lists → Cards</c> is a cycle, so references are preserved: each source object is
    /// mapped once per call. The four cyclic pairs are private partials that take the reference handler; their public
    /// entry points start one, and the list methods on the cycle pass it on.</item>
    /// </list>
    /// A destination member that nothing fills must be listed with <see cref="MapperIgnoreTargetAttribute"/>; anything
    /// else fails the build (FR-408).
    /// </summary>
    [Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target, UseReferenceHandling = true)]
    public static partial class ManagementMapper
    {
        // Entry points for the cyclic pairs: each call maps one graph with one reference handler.

        [UserMapping(Default = false)]
        public static CardDto ToCardDto(Card card) => MapCard(card, new PreserveReferenceHandler());

        [UserMapping(Default = false)]
        public static List<CardDto> ToCardDtos(IEnumerable<Card> cards)
        {
            var referenceHandler = new PreserveReferenceHandler();
            return cards is null ? [] : [.. cards.Select(card => MapCard(card, referenceHandler))];
        }

        [UserMapping(Default = false)]
        public static BoardDto ToBoardDto(Board board) => MapBoard(board, new PreserveReferenceHandler());

        [UserMapping(Default = false)]
        public static List<BoardDto> ToBoardDtos(IEnumerable<Board> boards)
        {
            var referenceHandler = new PreserveReferenceHandler();
            return boards is null ? [] : [.. boards.Select(board => MapBoard(board, referenceHandler))];
        }

        [UserMapping(Default = false)]
        public static BoardListDto ToBoardListDto(BoardList list) => MapBoardList(list, new PreserveReferenceHandler());

        [UserMapping(Default = false)]
        public static List<BoardListDto> ToBoardListDtos(IEnumerable<BoardList> lists)
        {
            var referenceHandler = new PreserveReferenceHandler();
            return lists is null ? [] : [.. lists.Select(list => MapBoardList(list, referenceHandler))];
        }

        [UserMapping(Default = false)]
        public static SprintDto ToSprintDto(Sprint sprint) => MapSprint(sprint, new PreserveReferenceHandler());

        [UserMapping(Default = false)]
        public static List<SprintDto> ToSprintDtos(IEnumerable<Sprint> sprints)
        {
            var referenceHandler = new PreserveReferenceHandler();
            return sprints is null ? [] : [.. sprints.Select(sprint => MapSprint(sprint, referenceHandler))];
        }

        // Other entry points.

        public static partial WorkspaceDto ToWorkspaceDto(Workspace workspace);

        [UserMapping(Default = false)]
        public static List<WorkspaceDto> ToWorkspaceDtos(IEnumerable<Workspace> workspaces) =>
            workspaces is null ? [] : [.. workspaces.Select(ToWorkspaceDto)];

        [MapperIgnoreTarget(nameof(GetBoardResponse.ActiveSprints))]
        [MapperIgnoreTarget(nameof(GetBoardResponse.SelectedSprint))]
        public static partial GetBoardResponse ToGetBoardResponse(Board board);

        [MapPropertyFromSource(nameof(GetWorkspaceBoardResponse.TotalUsers), Use = nameof(CountUsers))]
        public static partial GetWorkspaceBoardResponse ToGetWorkspaceBoardResponse(Board board);

        [UserMapping(Default = false)]
        public static List<GetWorkspaceBoardResponse> ToGetWorkspaceBoardResponses(IEnumerable<Board> boards) =>
            boards is null ? [] : [.. boards.Select(ToGetWorkspaceBoardResponse)];

        public static partial GetBoardListResponse ToGetBoardListResponse(BoardList list);

        [UserMapping(Default = false)]
        public static List<GetBoardListResponse> ToGetBoardListResponses(IEnumerable<BoardList> lists) =>
            lists is null ? [] : [.. lists.Select(ToGetBoardListResponse)];

        public static partial CheckListDto ToCheckListDto(CheckList checkList);

        public static partial CheckListItemDto ToCheckListItemDto(CheckListItem item);

        [MapperIgnoreTarget(nameof(LoadCardResponse.IssueTypes))]
        [MapperIgnoreTarget(nameof(LoadCardResponse.BoardLists))]
        [MapProperty(nameof(Card.Labels), nameof(LoadCardResponse.Labels), Use = nameof(MapLabelsOfCard))]
        [MapPropertyFromSource(nameof(LoadCardResponse.BoardId), Use = nameof(LoadCardBoardId))]
        [MapPropertyFromSource(nameof(LoadCardResponse.BoardType), Use = nameof(LoadCardBoardType))]
        [MapPropertyFromSource(nameof(LoadCardResponse.BoardTitle), Use = nameof(LoadCardBoardTitle))]
        [MapPropertyFromSource(nameof(LoadCardResponse.IsChild), Use = nameof(IsChildCard))]
        public static partial LoadCardResponse ToLoadCardResponse(Card card);

        [MapperIgnoreTarget(nameof(LabelDto.IsChecked))]
        public static partial LabelDto ToLabelDto(Label label);

        [MapperIgnoreTarget(nameof(LabelDto.Id))]
        [MapperIgnoreTarget(nameof(LabelDto.Colour))]
        [MapperIgnoreTarget(nameof(LabelDto.IsChecked))]
        [MapProperty($"{nameof(CardLabel.Label)}.{nameof(Label.Title)}", nameof(LabelDto.Title))]
        public static partial LabelDto ToLabelDto(CardLabel cardLabel);

        [MapPropertyFromSource(nameof(AttachmentDto.Url), Use = nameof(AttachmentUrl))]
        public static partial AttachmentDto ToAttachmentDto(Attachment attachment);

        [MapperIgnoreTarget(nameof(CardMemberDto.FirstName))]
        [MapperIgnoreTarget(nameof(CardMemberDto.LastName))]
        [MapperIgnoreTarget(nameof(CardMemberDto.UserName))]
        [MapperIgnoreTarget(nameof(CardMemberDto.ProfilePicture))]
        [MapProperty(nameof(UserCard.UserId), nameof(CardMemberDto.Id))]
        public static partial CardMemberDto ToCardMemberDto(UserCard userCard);

        public static partial CardMemberDto ToCardMemberDto(UserResponse user);

        [UserMapping(Default = false)]
        public static List<CardMemberDto> ToCardMemberDtos(IEnumerable<UserResponse> users) =>
            users is null ? [] : [.. users.Select(ToCardMemberDto)];

        public static partial UpdateListsPositionsResponse ToUpdateListsPositionsResponse(UpdateListsPositionsCommand command);

        public static partial IssueTypeDto ToIssueTypeDto(IssueType issueType);

        [UserMapping(Default = false)]
        public static List<IssueTypeDto> ToIssueTypeDtos(IEnumerable<IssueType> issueTypes) =>
            issueTypes is null ? [] : [.. issueTypes.Select(ToIssueTypeDto)];

        public static partial RetrospectiveDto ToRetrospectiveDto(Retrospective retrospective);

        [MapperIgnoreTarget(nameof(LinkDetailsDto.SourceCardBoard))]
        [MapperIgnoreTarget(nameof(LinkDetailsDto.SourceCardSerialKey))]
        [MapperIgnoreTarget(nameof(LinkDetailsDto.TargetCardBoard))]
        [MapperIgnoreTarget(nameof(LinkDetailsDto.TargetCardTitle))]
        [MapperIgnoreTarget(nameof(LinkDetailsDto.TargetCardSerialKey))]
        public static partial LinkDetailsDto ToLinkDetailsDto(Link link);

        // The cyclic pairs: their configuration lives here, on the partials that take the reference handler.

        [MapperIgnoreTarget(nameof(CardDto.BoardKey))]
        [MapperIgnoreTarget(nameof(CardDto.IsUpdating))]
        [MapperIgnoreTarget(nameof(CardDto.Hidden))]
        [MapPropertyFromSource(nameof(CardDto.TotalItems), Use = nameof(CountItems))]
        [MapPropertyFromSource(nameof(CardDto.TotalItemsCompleted), Use = nameof(CountCompletedItems))]
        [MapProperty(nameof(Card.Labels), nameof(CardDto.Labels), Use = nameof(MapLabelsOfCard))]
        [MapPropertyFromSource(nameof(CardDto.TotalAttachments), Use = nameof(CountAttachments))]
        [MapPropertyFromSource(nameof(CardDto.BoardList), Use = nameof(BoardListTitle))]
        [MapPropertyFromSource(nameof(CardDto.Completed), Use = nameof(IsCompleted))]
        [MapPropertyFromSource(nameof(CardDto.TotalComments), Use = nameof(CountComments))]
        [MapPropertyFromSource(nameof(CardDto.TotalChildren), Use = nameof(CountChildren))]
#nullable enable
        // Nullable context on: the reference handler is never null, so the generated code does not warn when it uses it.
        // Source and result stay nullable, so a null source still gives null.
        private static partial CardDto? MapCard(Card? card, [ReferenceHandler] IReferenceHandler referenceHandler);

        private static partial BoardDto? MapBoard(Board? board, [ReferenceHandler] IReferenceHandler referenceHandler);

        [MapperIgnoreTarget(nameof(BoardListDto.TitleEditing))]
        private static partial BoardListDto? MapBoardList(BoardList? list, [ReferenceHandler] IReferenceHandler referenceHandler);

        private static partial SprintDto? MapSprint(Sprint? sprint, [ReferenceHandler] IReferenceHandler referenceHandler);
#nullable restore

        // Null-safe collections: AutoMapper maps a null source collection to an empty one (FR-405). Mapperly uses a
        // method only for its exact type pair, so each one takes the List<T> that the members declare.

        private static List<CardDto> MapCards(List<Card> cards, [ReferenceHandler] IReferenceHandler referenceHandler) =>
            cards is null ? [] : [.. cards.Select(card => MapCard(card, referenceHandler))];

        private static List<BoardDto> MapBoards(List<Board> boards, [ReferenceHandler] IReferenceHandler referenceHandler) =>
            boards is null ? [] : [.. boards.Select(board => MapBoard(board, referenceHandler))];

        private static List<BoardListDto> MapBoardLists(List<BoardList> lists, [ReferenceHandler] IReferenceHandler referenceHandler) =>
            lists is null ? [] : [.. lists.Select(list => MapBoardList(list, referenceHandler))];

        private static List<CardMemberDto> MapCardMembers(List<UserCard> members) =>
            members is null ? [] : [.. members.Select(ToCardMemberDto)];

        private static List<LinkDetailsDto> MapLinks(List<Link> links) =>
            links is null ? [] : [.. links.Select(ToLinkDetailsDto)];

        private static List<CheckListDto> MapCheckLists(List<CheckList> checkLists) =>
            checkLists is null ? [] : [.. checkLists.Select(ToCheckListDto)];

        private static List<CheckListItemDto> MapCheckListItems(List<CheckListItem> items) =>
            items is null ? [] : [.. items.Select(ToCheckListItemDto)];

        private static List<AttachmentDto> MapAttachments(List<Attachment> attachments) =>
            attachments is null ? [] : [.. attachments.Select(ToAttachmentDto)];

        private static List<IssueTypeDto> MapIssueTypes(List<IssueType> issueTypes) => ToIssueTypeDtos(issueTypes);

        /// <summary>A copy, as AutoMapper made: the response does not share the command's dictionary.</summary>
        private static Dictionary<Guid, short> CopyListPositions(Dictionary<Guid, short> listPositions) =>
            listPositions is null ? [] : new Dictionary<Guid, short>(listPositions);

        // Custom rules. Each returns what AutoMapper's MapFrom gave when a link of the chain is null.

        private static List<LabelDto> MapLabelsOfCard(List<CardLabel> labels) =>
            labels is null ? [] : [.. labels.Select(cardLabel => ToLabelDto(cardLabel.Label))];

        private static int CountUsers(Board board) => board.Users?.Count ?? 0;

        private static int CountItems(Card card) =>
            card.CheckLists?.SelectMany(checkList => checkList.Items ?? []).Count() ?? 0;

        private static int CountCompletedItems(Card card) =>
            card.CheckLists?.SelectMany(checkList => checkList.Items ?? []).Count(item => item.IsChecked) ?? 0;

        private static int CountAttachments(Card card) => card.Attachments?.Count ?? 0;

        private static string BoardListTitle(Card card) => card.BoardList != null ? card.BoardList.Title : string.Empty;

        private static bool? IsCompleted(Card card) =>
            card.BoardList != null ? card.BoardList.CardStatus == BoardListCardStatus.DONE : null;

        private static int CountComments(Card card) => card.Comments?.Count ?? 0;

        private static int CountChildren(Card card) => card.Children?.Count ?? 0;

        private static Guid LoadCardBoardId(Card card) =>
            card.IssueType != null ? card.IssueType.BoardId : card.BoardList?.BoardId ?? Guid.Empty;

        /// <summary>From the list's board even when the card has an issue type (R-01 pins this).</summary>
        private static BoardType LoadCardBoardType(Card card) => card.BoardList?.Board?.Type ?? default;

        private static string LoadCardBoardTitle(Card card) =>
            card.IssueType != null ? card.IssueType.Board?.Title : card.BoardList?.Board?.Title;

        private static bool IsChildCard(Card card) => card.ParentCardId.HasValue;

        private static string AttachmentUrl(Attachment attachment) =>
            $"files/{attachment.Type.ToDescriptionString()}/{attachment.FileName}";
    }
}
