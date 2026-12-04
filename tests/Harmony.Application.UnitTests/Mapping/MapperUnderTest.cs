using AutoMapper;
using Harmony.Application.DTO;
using Harmony.Application.Features.Boards.Queries.Get;
using Harmony.Application.Features.Cards.Queries.LoadCard;
using Harmony.Application.Features.Lists.Commands.UpdateListsPositions;
using Harmony.Application.Features.Lists.Queries.GetBoardLists;
using Harmony.Application.Features.Workspaces.Queries.GetWorkspaceBoards;
using Harmony.Application.Responses;
using Harmony.Domain.Entities;

namespace Harmony.Application.UnitTests.Mapping
{
    /// <summary>
    /// The only place a mapping test touches the mapper (spec #46, FR-404). It calls AutoMapper until R-14
    /// switches this file to the Mapperly methods; no test body or expected value changes with it.
    /// </summary>
    public static class MapperUnderTest
    {
        private static readonly IMapper Mapper = MappingConfigurationFactory.CreateMapper();

        public static WorkspaceDto ToWorkspaceDto(Workspace workspace) => Mapper.Map<WorkspaceDto>(workspace);

        public static BoardDto ToBoardDto(Board board) => Mapper.Map<BoardDto>(board);

        public static GetBoardResponse ToGetBoardResponse(Board board) => Mapper.Map<GetBoardResponse>(board);

        public static GetWorkspaceBoardResponse ToGetWorkspaceBoardResponse(Board board) =>
            Mapper.Map<GetWorkspaceBoardResponse>(board);

        public static BoardListDto ToBoardListDto(BoardList list) => Mapper.Map<BoardListDto>(list);

        public static GetBoardListResponse ToGetBoardListResponse(BoardList list) => Mapper.Map<GetBoardListResponse>(list);

        public static CardDto ToCardDto(Card card) => Mapper.Map<CardDto>(card);

        public static CheckListDto ToCheckListDto(CheckList checkList) => Mapper.Map<CheckListDto>(checkList);

        public static CheckListItemDto ToCheckListItemDto(CheckListItem item) => Mapper.Map<CheckListItemDto>(item);

        public static LoadCardResponse ToLoadCardResponse(Card card) => Mapper.Map<LoadCardResponse>(card);

        public static LabelDto ToLabelDto(Label label) => Mapper.Map<LabelDto>(label);

        public static LabelDto ToLabelDto(CardLabel cardLabel) => Mapper.Map<LabelDto>(cardLabel);

        public static AttachmentDto ToAttachmentDto(Attachment attachment) => Mapper.Map<AttachmentDto>(attachment);

        public static CardMemberDto ToCardMemberDto(UserCard userCard) => Mapper.Map<CardMemberDto>(userCard);

        public static CardMemberDto ToCardMemberDto(UserResponse user) => Mapper.Map<CardMemberDto>(user);

        public static UpdateListsPositionsResponse ToUpdateListsPositionsResponse(UpdateListsPositionsCommand command) =>
            Mapper.Map<UpdateListsPositionsResponse>(command);

        public static IssueTypeDto ToIssueTypeDto(IssueType issueType) => Mapper.Map<IssueTypeDto>(issueType);

        public static SprintDto? ToSprintDto(Sprint? sprint) => Mapper.Map<SprintDto>(sprint);

        public static RetrospectiveDto ToRetrospectiveDto(Retrospective retrospective) =>
            Mapper.Map<RetrospectiveDto>(retrospective);

        public static LinkDetailsDto ToLinkDetailsDto(Link link) => Mapper.Map<LinkDetailsDto>(link);
    }
}
