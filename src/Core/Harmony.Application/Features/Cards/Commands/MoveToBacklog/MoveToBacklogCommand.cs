using Harmony.Application.Authorization;
using Harmony.Application.DTO;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Cards.Commands.MoveToBacklog
{
    /// <summary>
    /// Command to move items to backlog
    /// </summary>
    public class MoveToBacklogCommand : IRequest<IResult<List<CardDto>>>, IResourceRequest
    {
        public Guid BoardId { get; set; }
        public List<Guid> Cards { get; set; }

        public MoveToBacklogCommand(Guid boardId, List<Guid> cards)
        {
            BoardId = boardId;
            Cards = cards;
        }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

        void IResourceRequest.Declare(IResourceDeclaration declaration)
        {
            declaration.Primary(ResourceKind.Board, BoardId);
            declaration.SameBoard(ResourceKind.Card, Cards);
        }
    }
}
