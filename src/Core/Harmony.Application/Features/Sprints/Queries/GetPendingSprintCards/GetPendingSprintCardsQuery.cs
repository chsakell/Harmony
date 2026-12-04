using Harmony.Application.Authorization;
using Harmony.Application.Features.Boards.Queries.GetSprints;
using Harmony.Application.Requests;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Workspaces.Queries.GetSprints
{
    public class GetPendingSprintCardsQuery : PagedRequest, IRequest<IResult<GetPendingSprintCardsResponse>>, IResourceRequest
    {
        public GetPendingSprintCardsQuery(Guid boardId, Guid sprintId)
        {
            BoardId = boardId;
            SprintId = sprintId;
        }

        public Guid BoardId { get; set; }
        public Guid SprintId { get; set; }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Read;

        void IResourceRequest.Declare(IResourceDeclaration declaration)
        {
            declaration.Primary(ResourceKind.Board, BoardId);
            declaration.SameBoard(ResourceKind.Sprint, SprintId);
        }
    }
}