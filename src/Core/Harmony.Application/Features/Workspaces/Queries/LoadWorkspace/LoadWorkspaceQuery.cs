using Harmony.Application.Authorization;
using Harmony.Application.DTO;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Workspaces.Queries.LoadWorkspace
{
    public class LoadWorkspaceQuery : IRequest<IResult<List<BoardDto>>>, IResourceRequest
    {
        public Guid WorkspaceId { get; set; }

        public LoadWorkspaceQuery(Guid workspaceId)
        {
            WorkspaceId = workspaceId;
        }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.WorkspaceMember;

        void IResourceRequest.Declare(IResourceDeclaration declaration) => declaration.Primary(ResourceKind.Workspace, WorkspaceId);
    }
}