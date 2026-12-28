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

        /// <summary>The new sprint's start date; required when <see cref="CreateNewSprint"/> is true (spec #56, FR-606).</summary>
        public DateTime? NewSprintStartDate { get; set; }

        /// <summary>The new sprint's end date; required when <see cref="CreateNewSprint"/> is true (spec #56, FR-606).</summary>
        public DateTime? NewSprintEndDate { get; set; }

        /// <summary>
        /// The existing sprint named as destination: <see cref="MoveToSprintId"/>, with <see cref="Guid.Empty"/> counted as
        /// none (spec #56, FR-633). A method, so it is not part of the request body.
        /// </summary>
        public Guid? ExistingDestinationId() => MoveToSprintId == Guid.Empty ? null : MoveToSprintId;

        public CompleteSprintCommand(Guid boardId, Guid sprintId)
        {
            BoardId = boardId;
            SprintId = sprintId;
        }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

        void IResourceRequest.Declare(IResourceDeclaration declaration)
        {
            declaration.Primary(ResourceKind.Sprint, SprintId);
            declaration.SameBoard(ResourceKind.Sprint, ExistingDestinationId());
            declaration.WritesOwningBoardTo(boardId => BoardId = boardId);
        }
    }
}
