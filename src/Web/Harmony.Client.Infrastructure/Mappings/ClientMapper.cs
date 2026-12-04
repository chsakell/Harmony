using Harmony.Application.DTO;
using Harmony.Application.Features.Cards.Queries.LoadCard;
using Harmony.Application.Features.Lists.Queries.GetBoardLists;
using Harmony.Application.Responses;
using Harmony.Client.Infrastructure.Models.Account;
using Harmony.Client.Infrastructure.Models.Board;
using Riok.Mapperly.Abstractions;

namespace Harmony.Client.Infrastructure.Mappings
{
    /// <summary>
    /// Maps the responses the client loads to the models its pages edit (Mapperly, source-generated). It keeps
    /// AutoMapper's output (spec #46, FR-404, FR-405):
    /// <list type="bullet">
    /// <item>A null source collection becomes an empty one, through the null-safe list methods at the end.</item>
    /// <item>A list of DTOs that the model keeps as they are is a new list holding the same DTOs, so the page can add
    /// and remove items without changing the response; a single DTO kept as it is, such as the sprint, is the same
    /// instance.</item>
    /// </list>
    /// A destination member that nothing fills must be listed with <see cref="MapperIgnoreTargetAttribute"/>; anything
    /// else fails the build (FR-408).
    /// </summary>
    [Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
    public static partial class ClientMapper
    {
        /// <summary>The upload flag, the activities and the comments belong to the page, which fills them later.</summary>
        [MapperIgnoreTarget(nameof(EditableCardModel.UploadingAttachment))]
        [MapperIgnoreTarget(nameof(EditableCardModel.Activities))]
        [MapperIgnoreTarget(nameof(EditableCardModel.Comments))]
        public static partial EditableCardModel ToEditableCardModel(LoadCardResponse card);

        /// <summary>The name and the new-card helpers belong to the board page.</summary>
        [MapperIgnoreTarget(nameof(EditableBoardListModel.Name))]
        [MapperIgnoreTarget(nameof(EditableBoardListModel.NewCardName))]
        [MapperIgnoreTarget(nameof(EditableBoardListModel.NewTaskOpen))]
        public static partial EditableBoardListModel ToEditableBoardListModel(BoardListDto list);

        /// <summary>The new-item helper belongs to the card page.</summary>
        [MapperIgnoreTarget(nameof(EditableCheckListModel.NewItem))]
        public static partial EditableCheckListModel ToEditableCheckListModel(CheckListDto checkList);

        /// <summary>The date picker is the page's component reference.</summary>
        [MapperIgnoreTarget(nameof(EditableCheckListItemModel.DatePicker))]
        public static partial EditableCheckListItemModel ToEditableCheckListItemModel(CheckListItemDto item);

        public static partial UserModel ToUserModel(UserResponse user);

        /// <summary>As AutoMapper converted it: a list position above 255 throws instead of wrapping.</summary>
        private static byte ToPosition(short position) => Convert.ToByte(position);

        // Null-safe list methods: Mapperly uses each one for its exact list type.

        private static List<EditableCheckListModel> MapCheckLists(List<CheckListDto> checkLists) =>
            checkLists is null ? [] : [.. checkLists.Select(ToEditableCheckListModel)];

        private static List<EditableCheckListItemModel> MapCheckListItems(List<CheckListItemDto> items) =>
            items is null ? [] : [.. items.Select(ToEditableCheckListItemModel)];

        private static List<AttachmentDto> CopyAttachments(List<AttachmentDto> attachments) =>
            attachments is null ? [] : [.. attachments];

        private static List<CardMemberDto> CopyMembers(List<CardMemberDto> members) => members is null ? [] : [.. members];

        private static List<LabelDto> CopyLabels(List<LabelDto> labels) => labels is null ? [] : [.. labels];

        private static List<CardDto> CopyCards(List<CardDto> cards) => cards is null ? [] : [.. cards];

        private static List<IssueTypeDto> CopyIssueTypes(List<IssueTypeDto> issueTypes) =>
            issueTypes is null ? [] : [.. issueTypes];

        private static List<GetBoardListResponse> CopyBoardLists(List<GetBoardListResponse> boardLists) =>
            boardLists is null ? [] : [.. boardLists];

        private static List<LinkDetailsDto> CopyLinks(List<LinkDetailsDto> links) => links is null ? [] : [.. links];
    }
}
