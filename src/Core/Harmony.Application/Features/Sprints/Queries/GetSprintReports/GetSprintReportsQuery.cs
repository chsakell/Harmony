using Harmony.Application.Authorization;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Sprints.Queries.GetSprintReports
{
    public class GetSprintReportsQuery : IRequest<IResult<GetSprintReportsResponse>>, IResourceRequest
    {
        public GetSprintReportsQuery(Guid sprintId)
        {
            SprintId = sprintId;
        }
        public Guid SprintId { get; set; }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Read;

        void IResourceRequest.Declare(IResourceDeclaration declaration) => declaration.Primary(ResourceKind.Sprint, SprintId);
    }
}