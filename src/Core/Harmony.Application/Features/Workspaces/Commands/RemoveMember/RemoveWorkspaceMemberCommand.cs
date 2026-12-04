using Harmony.Application.Authorization;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Workspaces.Commands.RemoveMember
{
    /// <summary>
    /// Command for removing a workspace member
    /// </summary>
    public class RemoveWorkspaceMemberCommand : IRequest<Result<bool>>, IResourceRequest
    {
        public string UserId { get; set; }
        public Guid WorkspaceId { get; set; }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.WorkspaceCreator;

        void IResourceRequest.Declare(IResourceDeclaration declaration) => declaration.Primary(ResourceKind.Workspace, WorkspaceId);
    }
}
