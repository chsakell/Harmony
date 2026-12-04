using Harmony.Application.Authorization;
using Harmony.Application.DTO;
using Harmony.Application.Requests;
using Harmony.Domain.Enums;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Boards.Queries.GetSprints
{
    public class GetSprintsQuery : PagedRequest, IRequest<PaginatedResult<SprintDto>>, IResourceRequest
    {
        public Guid BoardId { get; set; }

        public GetSprintsQuery(Guid boardId)
        {
            BoardId = boardId;
        }

        public string SearchTerm { get; set; }
        public List<SprintStatus> Statuses { get; set; }

        public GetSprintsQuery(Guid workspaceId, int pageNumber, int pageSize,
            string searchTerm, string orderBy)
        {
            BoardId = workspaceId;
            PageNumber = pageNumber;
            PageSize = pageSize;
            SearchTerm = searchTerm;

            if (!string.IsNullOrWhiteSpace(orderBy))
            {
                OrderBy = orderBy.Split(',');
            }
        }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Read;

        void IResourceRequest.Declare(IResourceDeclaration declaration) => declaration.Primary(ResourceKind.Board, BoardId);
    }
}