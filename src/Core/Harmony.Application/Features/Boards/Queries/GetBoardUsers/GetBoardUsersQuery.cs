using Harmony.Application.Authorization;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Boards.Queries.GetBoardUsers
{
    /// <summary>
    /// Query for getting a board's users
    /// </summary>
    public class GetBoardUsersQuery : IRequest<Result<List<UserBoardResponse>>>, IResourceRequest
    {
        public Guid BoardId { get; set; }

        public GetBoardUsersQuery(Guid boardId)
        {
            BoardId = boardId;
        }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Read;

        void IResourceRequest.Declare(IResourceDeclaration declaration) => declaration.Primary(ResourceKind.Board, BoardId);
    }
}