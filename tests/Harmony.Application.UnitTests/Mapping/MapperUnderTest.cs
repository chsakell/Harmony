using Harmony.Application.DTO;
using Harmony.Application.Features.Boards.Queries.Get;
using Harmony.Application.Features.Cards.Queries.LoadCard;
using Harmony.Application.Features.Lists.Commands.UpdateListsPositions;
using Harmony.Application.Features.Lists.Queries.GetBoardLists;
using Harmony.Application.Features.Workspaces.Queries.GetWorkspaceBoards;
using Harmony.Application.Mappings.Management;
using Harmony.Application.Responses;
using Harmony.Domain.Entities;

namespace Harmony.Application.UnitTests.Mapping
{
    /// <summary>
    /// The only place a mapping test touches the mapper (spec #46, FR-404). It called AutoMapper until R-14 switched
    /// it to <see cref="ManagementMapper"/>; no test body or expected value changed with it.
    /// </summary>
    public static class MapperUnderTest
    {
        public static WorkspaceDto ToWorkspaceDto(Workspace workspace) => ManagementMapper.ToWorkspaceDto(workspace);

        public static BoardDto ToBoardDto(Board board) => ManagementMapper.ToBoardDto(board);

        public static GetBoardResponse ToGetBoardResponse(Board board) => ManagementMapper.ToGetBoardResponse(board);

        public static GetWorkspaceBoardResponse ToGetWorkspaceBoardResponse(Board board) =>
            ManagementMapper.ToGetWorkspaceBoardResponse(board);

        public static BoardListDto ToBoardListDto(BoardList list) => ManagementMapper.ToBoardListDto(list);

        public static GetBoardListResponse ToGetBoardListResponse(BoardList list) => ManagementMapper.ToGetBoardListResponse(list);

        public static CardDto ToCardDto(Card card) => ManagementMapper.ToCardDto(card);

        public static CheckListDto ToCheckListDto(CheckList checkList) => ManagementMapper.ToCheckListDto(checkList);

        public static CheckListItemDto ToCheckListItemDto(CheckListItem item) => ManagementMapper.ToCheckListItemDto(item);

        public static LoadCardResponse ToLoadCardResponse(Card card) => ManagementMapper.ToLoadCardResponse(card);

        public static LabelDto ToLabelDto(Label label) => ManagementMapper.ToLabelDto(label);

        public static LabelDto ToLabelDto(CardLabel cardLabel) => ManagementMapper.ToLabelDto(cardLabel);

        public static AttachmentDto ToAttachmentDto(Attachment attachment) => ManagementMapper.ToAttachmentDto(attachment);

        public static CardMemberDto ToCardMemberDto(UserCard userCard) => ManagementMapper.ToCardMemberDto(userCard);

        public static CardMemberDto ToCardMemberDto(UserResponse user) => ManagementMapper.ToCardMemberDto(user);

        public static UpdateListsPositionsResponse ToUpdateListsPositionsResponse(UpdateListsPositionsCommand command) =>
            ManagementMapper.ToUpdateListsPositionsResponse(command);

        public static IssueTypeDto ToIssueTypeDto(IssueType issueType) => ManagementMapper.ToIssueTypeDto(issueType);

        public static SprintDto? ToSprintDto(Sprint? sprint) => ManagementMapper.ToSprintDto(sprint);

        public static RetrospectiveDto ToRetrospectiveDto(Retrospective retrospective) =>
            ManagementMapper.ToRetrospectiveDto(retrospective);

        public static LinkDetailsDto ToLinkDetailsDto(Link link) => ManagementMapper.ToLinkDetailsDto(link);
    }
}
