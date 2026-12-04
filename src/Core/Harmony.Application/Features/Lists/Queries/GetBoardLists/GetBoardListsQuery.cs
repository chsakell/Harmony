using Harmony.Application.Authorization;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Lists.Queries.GetBoardLists
{
    /// <summary>
    /// Query for returning board lists
    /// </summary>
    public class GetBoardListsQuery : IRequest<IResult<List<GetBoardListResponse>>>, IResourceRequest
    {
        public Guid BoardId { get; set; }

        public GetBoardListsQuery(Guid boardId)
        {
            BoardId = boardId;
        }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Read;

        void IResourceRequest.Declare(IResourceDeclaration declaration) => declaration.Primary(ResourceKind.Board, BoardId);
    }
}