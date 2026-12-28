using Harmony.Application.Contracts.Persistence;
using Harmony.Application.Contracts.Repositories;
using Harmony.Shared.Wrapper;
using Mediator;
using Harmony.Domain.Entities;
using Microsoft.Extensions.Localization;
using Harmony.Application.Contracts.Services;
using Harmony.Domain.Enums;
using Harmony.Application.DTO;
using Harmony.Application.Features.Sprints;
using Harmony.Application.Mappings.Management;

namespace Harmony.Application.Features.Boards.Commands.CreateSprint
{
    /// <summary>
    /// Handler for creating sprints
    /// </summary>
    public class CreateEditSprintCommandHandler : IRequestHandler<CreateEditSprintCommand, Result<SprintDto>>
    {
        private readonly ICurrentUserService _currentUserService;
        private readonly ISprintRepository _sprintRepository;
        private readonly IBoardLock _boardLock;
        private readonly IStringLocalizer<CreateEditSprintCommandHandler> _localizer;

        public CreateEditSprintCommandHandler(ICurrentUserService currentUserService,
            ISprintRepository sprintRepository,
            IBoardLock boardLock,
            IStringLocalizer<CreateEditSprintCommandHandler> localizer)
        {
            _currentUserService = currentUserService;
            _sprintRepository = sprintRepository;
            _boardLock = boardLock;
            _localizer = localizer;
        }

        public async ValueTask<Result<SprintDto>> Handle(CreateEditSprintCommand request, CancellationToken cancellationToken)
        {
            var userId = _currentUserService.UserId;

            if (string.IsNullOrEmpty(userId))
            {
                return await Result<SprintDto>.FailAsync(_localizer["Login required to complete this operator"]);
            }

            if (request.StartDate.HasValue && request.EndDate.HasValue
                && request.StartDate > request.EndDate)
            {
                return await Result<SprintDto>.FailAsync(_localizer["Due date must be greater than start date"]);
            }

            if (request.SprintId.HasValue)
            {
                return await EditAsync(request, request.SprintId.Value, cancellationToken);
            }

            // Creating a sprint is not a lifecycle action and checks nothing stored, so it takes no lock.
            var sprint = new Sprint()
            {
                Name = request.Name,
                Goal = request.Goal,
                StartDate = request.StartDate,
                EndDate = request.EndDate,
                BoardId = request.BoardId,
                Status = SprintStatus.Idle
            };

            if (await _sprintRepository.CreateAsync(sprint) > 0)
            {
                return await Result<SprintDto>.SuccessAsync(ManagementMapper.ToSprintDto(sprint), _localizer["Sprint created"]);
            }

            return await Result<SprintDto>.FailAsync(_localizer["Operation failed"]);
        }

        /// <summary>
        /// Edits a sprint under the board lock, with the date rules of its stored status (spec #56, FR-618 to FR-623,
        /// FR-634). Any return before the commit rolls back.
        /// </summary>
        private async Task<Result<SprintDto>> EditAsync(CreateEditSprintCommand request, Guid sprintId, CancellationToken cancellationToken)
        {
            await using var transaction = await _boardLock.BeginAsync(request.BoardId, cancellationToken);

            var sprint = await _sprintRepository.GetSprint(sprintId);

            if (sprint == null)
            {
                return await Result<SprintDto>.FailAsync(_localizer[SprintLifecycleMessages.SprintGone], ResultCode.Conflict);
            }

            var refusal = DateRefusal(sprint, request.StartDate, request.EndDate);

            if (refusal != null)
            {
                return await Result<SprintDto>.FailAsync(_localizer[refusal], ResultCode.Conflict);
            }

            sprint.Name = request.Name;
            sprint.Goal = request.Goal;

            switch (sprint.Status)
            {
                case SprintStatus.Completed:
                    // FR-619: the dates are the stored ones.
                    break;
                case SprintStatus.Active:
                    // FR-620, FR-621: a stored start date is kept; an empty one may be set once.
                    sprint.StartDate ??= request.StartDate;
                    sprint.EndDate = request.EndDate;
                    break;
                default:
                    // FR-634
                    sprint.StartDate = request.StartDate;
                    sprint.EndDate = request.EndDate;
                    break;
            }

            if (await _sprintRepository.Update(sprint) > 0)
            {
                await transaction.CommitAsync();

                return await Result<SprintDto>.SuccessAsync(ManagementMapper.ToSprintDto(sprint), _localizer["Sprint updated"]);
            }

            return await Result<SprintDto>.FailAsync(_localizer["Operation failed"]);
        }

        /// <summary>The 409 refusal of an edit's dates for the sprint's stored status, or null if the dates may be stored.</summary>
        private static string DateRefusal(Sprint sprint, DateTime? start, DateTime? end)
        {
            switch (sprint.Status)
            {
                case SprintStatus.Completed:
                    // FR-618
                    return SameDate(sprint.StartDate, start) && SameDate(sprint.EndDate, end)
                        ? null : SprintLifecycleMessages.CompletedKeepsDates;
                case SprintStatus.Active:
                    // FR-622
                    if ((sprint.StartDate.HasValue && !start.HasValue) || (sprint.EndDate.HasValue && !end.HasValue))
                    {
                        return SprintLifecycleMessages.RunningKeepsDates;
                    }

                    // FR-620
                    return sprint.StartDate.HasValue && !SameDate(sprint.StartDate, start)
                        ? SprintLifecycleMessages.RunningKeepsStart : null;
                default:
                    return null;
            }
        }

        private static bool SameDate(DateTime? stored, DateTime? requested) => stored?.Date == requested?.Date;
    }
}
