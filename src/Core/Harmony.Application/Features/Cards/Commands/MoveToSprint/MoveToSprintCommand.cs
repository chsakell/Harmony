using Harmony.Application.Authorization;
using Harmony.Application.DTO;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Cards.Commands.MoveToSprint
{
    /// <summary>
    /// Command to move items to a sprint
    /// </summary>
    public class MoveToSprintCommand : IRequest<IResult<List<CardDto>>>, IResourceRequest
    {
        public Guid BoardId { get; set; }
        public Guid SprintId { get; set; }
        public Guid BoardListId { get; set; }
        public List<Guid> Cards { get; set; }

        public MoveToSprintCommand(Guid boardId, Guid sprintId,
            Guid boardListId, List<Guid> cards)
        {
            BoardId = boardId;
            SprintId = sprintId;
            BoardListId = boardListId;
            Cards = cards;
        }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

        void IResourceRequest.Declare(IResourceDeclaration declaration)
        {
            declaration.Primary(ResourceKind.Board, BoardId);
            declaration.SameBoard(ResourceKind.Sprint, SprintId);
            declaration.SameBoard(ResourceKind.List, BoardListId);
            declaration.SameBoard(ResourceKind.Card, Cards);
        }
    }
}
