using Harmony.Application.Authorization;
using Harmony.Shared.Wrapper;
using Mediator;
using System.ComponentModel.DataAnnotations;

namespace Harmony.Application.Features.Sprints.Commands.CompleteSprint
{
    /// <summary>
    /// Command to Complete a sprint
    /// </summary>
    public class CompleteSprintCommand : IRequest<Result<bool>>, IResourceRequest
    {
        [Required]
        public Guid BoardId { get; set; }
        public Guid SprintId { get; set; }
        public bool CreateNewSprint { get; set; }
        public bool MoveToBacklog { get; set; }
        public Guid? MoveToSprintId { get; set; }

        public CompleteSprintCommand(Guid boardId, Guid sprintId)
        {
            BoardId = boardId;
            SprintId = sprintId;
        }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

        void IResourceRequest.Declare(IResourceDeclaration declaration)
        {
            declaration.Primary(ResourceKind.Sprint, SprintId);
            declaration.SameBoard(ResourceKind.Sprint, MoveToSprintId);
            declaration.WritesOwningBoardTo(boardId => BoardId = boardId);
        }
    }
}
