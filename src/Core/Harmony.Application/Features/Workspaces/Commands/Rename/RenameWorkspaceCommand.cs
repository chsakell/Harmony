using Harmony.Application.Authorization;
using Harmony.Shared.Wrapper;
using Mediator;
using System.ComponentModel.DataAnnotations;

namespace Harmony.Application.Features.Workspaces.Commands.Rename
{
    /// <summary>
    /// Command for renaming a workspace
    /// </summary>
    public class RenameWorkspaceStatusCommand : IRequest<Result<bool>>, IResourceRequest
    {
        public Guid Id { get; set; }

        [Required]
        [MaxLength(50)]
        public string Name { get; set; }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.WorkspaceCreator;

        void IResourceRequest.Declare(IResourceDeclaration declaration) => declaration.Primary(ResourceKind.Workspace, Id);
    }
}
