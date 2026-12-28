using Harmony.Application.Authorization;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Sprints.Commands.DeleteSprint
{
    /// <summary>
    /// Command to delete an Idle sprint (spec #56, FR-624).
    /// </summary>
    public class DeleteSprintCommand : IRequest<Result<bool>>, IResourceRequest
    {
        public Guid BoardId { get; set; }

        public Guid SprintId { get; set; }

        public DeleteSprintCommand(Guid boardId, Guid sprintId)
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
