using Harmony.Application.Authorization;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Boards.Queries.SearchBoardUsers
{
    /// <summary>
    /// Query for searching a board's users
    /// </summary>
    public class SearchBoardUsersQuery : IRequest<Result<List<SearchBoardUserResponse>>>, IResourceRequest
    {
        public Guid BoardId { get; set; }
        public string SearchTerm { get; set; }

        public SearchBoardUsersQuery(Guid boardId, string searchTerm)
        {
            BoardId = boardId;
            SearchTerm = searchTerm;
        }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Read;

        void IResourceRequest.Declare(IResourceDeclaration declaration) => declaration.Primary(ResourceKind.Board, BoardId);
    }
}