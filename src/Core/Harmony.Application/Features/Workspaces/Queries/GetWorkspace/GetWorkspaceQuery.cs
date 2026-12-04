using Harmony.Application.Authorization;
using Harmony.Application.DTO;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Workspaces.Queries.GetWorkspace
{
    public class GetWorkspaceQuery : IRequest<IResult<WorkspaceDto>>, IResourceRequest
    {
        public Guid WorkspaceId { get; set; }

        public GetWorkspaceQuery(Guid workspaceId)
        {
            WorkspaceId = workspaceId;
        }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.WorkspaceMember;

        void IResourceRequest.Declare(IResourceDeclaration declaration) => declaration.Primary(ResourceKind.Workspace, WorkspaceId);
    }
}