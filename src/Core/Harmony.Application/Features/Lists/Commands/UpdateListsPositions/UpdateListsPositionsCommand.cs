using Harmony.Application.Authorization;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Lists.Commands.UpdateListsPositions
{
    public class UpdateListsPositionsCommand : IRequest<Result<UpdateListsPositionsResponse>>, IResourceRequest
    {
        public Guid BoardId { get; set; }
        public Dictionary<Guid, short> ListPositions { get; set; }

        public UpdateListsPositionsCommand(Guid boardId, Dictionary<Guid, short> listPositions)
        {
            BoardId = boardId;
            ListPositions = listPositions;
        }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

        void IResourceRequest.Declare(IResourceDeclaration declaration)
        {
            declaration.Primary(ResourceKind.Board, BoardId);
            declaration.SameBoard(ResourceKind.List, ListPositions?.Keys);
        }
    }
}
