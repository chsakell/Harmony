using Harmony.Application.Authorization;
using Harmony.Application.DTO;
using Harmony.Shared.Wrapper;
using Mediator;
using System.ComponentModel.DataAnnotations;

namespace Harmony.Application.Features.Boards.Commands.CreateSprint
{
    /// <summary>
    /// Command to create sprint
    /// </summary>
    public class CreateEditSprintCommand : IRequest<Result<SprintDto>>, IResourceRequest, IValidatableObject
    {
        [Required]
        public Guid BoardId { get; set; }

        public Guid? SprintId { get; set; }

        public CreateEditSprintCommand(Guid boardId)
        {
            BoardId = boardId;
        }

        [Required]
        [MaxLength(50)]
        public string Name { get; set; }

        [MaxLength(200)]
        public string Goal { get; set; }

        public DateTime? StartDate { get; set; }

        public DateTime? EndDate { get; set; }

        /// <summary>
        /// Creating a sprint requires both dates. An edit may send empty dates: the handler applies the date rules of
        /// the sprint's stored status (spec #56, FR-618 to FR-623, FR-634).
        /// </summary>
        IEnumerable<ValidationResult> IValidatableObject.Validate(ValidationContext validationContext)
        {
            if (SprintId.HasValue)
            {
                yield break;
            }

            if (!StartDate.HasValue)
            {
                yield return new ValidationResult("The StartDate field is required.", [nameof(StartDate)]);
            }

            if (!EndDate.HasValue)
            {
                yield return new ValidationResult("The EndDate field is required.", [nameof(EndDate)]);
            }
        }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

        void IResourceRequest.Declare(IResourceDeclaration declaration)
        {
            declaration.Primary(ResourceKind.Board, BoardId);
            declaration.SameBoard(ResourceKind.Sprint, SprintId);
        }
    }
}
