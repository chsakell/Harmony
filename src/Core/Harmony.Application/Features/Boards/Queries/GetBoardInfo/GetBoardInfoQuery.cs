using Harmony.Application.Authorization;
using Harmony.Application.Models;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Boards.Queries.GetBoardInfo
{
    /// <summary>
    /// Query for getting a board's details
    /// </summary>
    public class GetBoardInfoQuery : IRequest<Result<BoardInfo>>, IResourceRequest
    {
        public Guid BoardId { get; set; }

        public GetBoardInfoQuery(Guid boardId)
        {
            BoardId = boardId;
        }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Read;

        void IResourceRequest.Declare(IResourceDeclaration declaration) => declaration.Primary(ResourceKind.Board, BoardId);
    }
}