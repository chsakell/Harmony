using Harmony.Application.Authorization;
using Harmony.Domain.Enums;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Workspaces.Commands.UpdateStatus
{
    /// <summary>
    /// Command for updating workspace status
    /// </summary>
    public class UpdateWorkspaceStatusCommand : IRequest<Result<bool>>, IResourceRequest
    {
        public Guid Id { get; set; }

        public WorkspaceStatus Status { get; set; }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.WorkspaceCreator;

        void IResourceRequest.Declare(IResourceDeclaration declaration) => declaration.Primary(ResourceKind.Workspace, Id);
    }
}
