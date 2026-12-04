using Harmony.Application.Authorization;
using Harmony.Shared.Wrapper;
using Mediator;
using System.ComponentModel.DataAnnotations;

namespace Harmony.Application.Features.Sprints.Commands.StartSprint
{
    /// <summary>
    /// Command to start a sprint
    /// </summary>
    public class StartSprintCommand : IRequest<Result<bool>>, IResourceRequest
    {
        [Required]
        public Guid BoardId { get; set; }

        public Guid SprintId { get; set; }

        public StartSprintCommand(Guid boardId, Guid sprintId)
        {
            BoardId = boardId;
            SprintId = sprintId;
        }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

        void IResourceRequest.Declare(IResourceDeclaration declaration)
        {
            declaration.Primary(ResourceKind.Sprint, SprintId);
            declaration.WritesOwningBoardTo(boardId => BoardId = boardId);
        }
    }
}
