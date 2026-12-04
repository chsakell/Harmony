using Harmony.Application.Authorization;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Boards.Queries.Get
{
    /// <summary>
    /// Query for getting a board
    /// </summary>
    public class GetBoardQuery : IRequest<IResult<GetBoardResponse>>, IResourceRequest
    {
        public Guid BoardId { get; set; }
        public int MaxCardsPerList { get; set; }
        public Guid? SprintId { get; set; }
        public List<Guid>? IssueTypeIds { get; set; }
        public List<string> Assignees { get; set; }
        public List<Guid>? ListIds { get; set; }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Read;

        void IResourceRequest.Declare(IResourceDeclaration declaration) => declaration.Primary(ResourceKind.Board, BoardId);
    }
}