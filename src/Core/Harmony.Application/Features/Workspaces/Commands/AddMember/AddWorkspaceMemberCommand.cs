using Harmony.Application.Authorization;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Workspaces.Commands.AddMember
{
    /// <summary>
    /// Command for adding workspace member
    /// </summary>
    public class AddWorkspaceMemberCommand : IRequest<Result<bool>>, IResourceRequest
    {
        public AddWorkspaceMemberCommand(string userId, Guid workspaceId)
        {
            UserId = userId;
            WorkspaceId = workspaceId;
        }

        public string UserId { get; set; }
        public Guid WorkspaceId { get; set; }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.WorkspaceCreator;

        void IResourceRequest.Declare(IResourceDeclaration declaration) => declaration.Primary(ResourceKind.Workspace, WorkspaceId);
    }
}
