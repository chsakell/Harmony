using Harmony.Application.Authorization;
using Harmony.Application.DTO;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Workspaces.Queries.GetIssueTypes
{
    public class GetIssueTypesQuery : IRequest<IResult<List<IssueTypeDto>>>, IResourceRequest
    {
        public Guid BoardId { get; set; }
        public bool NormalOnly { get; set; } = true;

        public GetIssueTypesQuery(Guid boardId)
        {
            BoardId = boardId;
        }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Read;

        void IResourceRequest.Declare(IResourceDeclaration declaration) => declaration.Primary(ResourceKind.Board, BoardId);
    }
}