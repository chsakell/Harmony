using Harmony.Application.Contracts.Persistence;
using Harmony.Application.Contracts.Repositories;
using Harmony.Shared.Wrapper;
using Mediator;
using Microsoft.Extensions.Localization;
using Harmony.Application.Contracts.Services;
using Harmony.Domain.Enums;

namespace Harmony.Application.Features.Sprints.Commands.StartSprint
{
    /// <summary>
    /// Handler for starting sprints
    /// </summary>
    public class StartSprintCommandHandler : IRequestHandler<StartSprintCommand, Result<bool>>
    {
        private readonly ICurrentUserService _currentUserService;
        private readonly ISprintRepository _sprintRepository;
        private readonly IBoardLock _boardLock;
        private readonly IStringLocalizer<StartSprintCommandHandler> _localizer;

        public StartSprintCommandHandler(ICurrentUserService currentUserService,
            ISprintRepository sprintRepository,
            IBoardLock boardLock,
            IStringLocalizer<StartSprintCommandHandler> localizer)
        {
            _currentUserService = currentUserService;
            _sprintRepository = sprintRepository;
            _boardLock = boardLock;
            _localizer = localizer;
        }

        public async ValueTask<Result<bool>> Handle(StartSprintCommand request, CancellationToken cancellationToken)
        {
            var userId = _currentUserService.UserId;

            if (string.IsNullOrEmpty(userId))
            {
                return await Result<bool>.FailAsync(_localizer["Login required to complete this operator"]);
            }

            // The board lock serializes the lifecycle actions of a board; any return before the commit rolls back
            // (spec #56, FR-614; ADR 2026-12-08).
            await using var transaction = await _boardLock.BeginAsync(request.BoardId, cancellationToken);

            var sprint = await _sprintRepository.GetSprint(request.SprintId);

            if (sprint == null)
            {
                return await Result<bool>.FailAsync(_localizer[SprintLifecycleMessages.SprintGone], ResultCode.Conflict);
            }

            // FR-615
            if (sprint.Status != SprintStatus.Idle)
            {
                return await Result<bool>.FailAsync(_localizer[SprintLifecycleMessages.OnlyIdleStarts], ResultCode.Conflict);
            }

            // FR-616
            if (!sprint.StartDate.HasValue || !sprint.EndDate.HasValue)
            {
                return await Result<bool>.FailAsync(_localizer[SprintLifecycleMessages.StartNeedsDates], ResultCode.Conflict);
            }

            // FR-617: other Active sprints of the board do not matter.
            sprint.Status = SprintStatus.Active;

            var dbResult = await _sprintRepository.Update(sprint);

            if (dbResult > 0)
            {
                await transaction.CommitAsync();

                return await Result<bool>.SuccessAsync(true, _localizer["Sprint has started"]);
            }

            return await Result<bool>.FailAsync(_localizer["Operation failed"]);
        }
    }
}
