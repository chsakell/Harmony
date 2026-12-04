using Harmony.Application.Authorization;
using Harmony.Application.DTO;
using Harmony.Shared.Wrapper;
using Mediator;
using System.ComponentModel.DataAnnotations;

namespace Harmony.Application.Features.Workspaces.Commands.Create
{
    /// <summary>
    /// Command for creating workspace
    /// </summary>
    public class CreateOrEditWorkspaceCommand : IRequest<Result<WorkspaceDto>>, IResourceRequest
    {
        public Guid? WorkspaceId { get; set; }
        [Required]
        [MaxLength(50)]
        public string Name { get; set; }

        [MaxLength(500)]
        [Required]
        public string Description { get; set; }
        public bool IsPublic { get; set; }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.WorkspaceCreator;

        void IResourceRequest.Declare(IResourceDeclaration declaration) => declaration.OptionalPrimary(ResourceKind.Workspace, WorkspaceId);
    }
}
