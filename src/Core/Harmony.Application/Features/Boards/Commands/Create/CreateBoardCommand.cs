using Harmony.Application.Authorization;
using Harmony.Application.DTO;
using Harmony.Domain.Enums;
using Harmony.Shared.Wrapper;
using Mediator;
using System.ComponentModel.DataAnnotations;

namespace Harmony.Application.Features.Boards.Commands.Create
{
    /// <summary>
    /// Command to create board
    /// </summary>
    public class CreateBoardCommand : IRequest<Result<BoardDto>>, IResourceRequest
    {
        [Required]
        [MaxLength(300)]
        [MinLength(5)]
        public string Title { get; set; }

        [Required]
        [MaxLength(100)]
        public string Description { get; set; }

        [Required]
        public string WorkspaceId { get; set; }
        public BoardVisibility Visibility { get; set; }

        [Required]
        public BoardType BoardType { get; set; }

        [Required]
        [MaxLength(5)]
        [MinLength(3)]
        [RegularExpression("[a-zA-Z]{3,5}")]
        public string Key { get; set; }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.WorkspaceMember;

        void IResourceRequest.Declare(IResourceDeclaration declaration) => declaration.Primary(ResourceKind.Workspace, WorkspaceId);
    }
}
