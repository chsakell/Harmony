using Harmony.Application.Contracts.Persistence;
using Harmony.Application.Contracts.Repositories;
using Harmony.Application.Contracts.Services;
using Harmony.Application.Contracts.Services.Management;
using Harmony.Domain.Enums;
using Harmony.Shared.Wrapper;
using Mediator;
using Microsoft.Extensions.Localization;

namespace Harmony.Application.Features.Sprints.Commands.DeleteSprint
{
    /// <summary>
    /// Deletes an Idle sprint under the board lock (spec #56, FR-625, FR-626): its issues that are not archived go to the
    /// end of the backlog, its archived issues and its retrospective lose the link, and then the sprint is deleted, in one
    /// transaction.
    /// </summary>
    public class DeleteSprintCommandHandler : IRequestHandler<DeleteSprintCommand, Result<bool>>
    {
        private readonly ICurrentUserService _currentUserService;
        private readonly ISprintRepository _sprintRepository;
        private readonly ICardRepository _cardRepository;
        private readonly ICardService _cardService;
        private readonly IRetrospectiveRepository _retrospectiveRepository;
        private readonly IBoardLock _boardLock;
        private readonly IStringLocalizer<DeleteSprintCommandHandler> _localizer;

        public DeleteSprintCommandHandler(ICurrentUserService currentUserService,
            ISprintRepository sprintRepository,
            ICardRepository cardRepository,
            ICardService cardService,
            IRetrospectiveRepository retrospectiveRepository,
            IBoardLock boardLock,
            IStringLocalizer<DeleteSprintCommandHandler> localizer)
        {
            _currentUserService = currentUserService;
            _sprintRepository = sprintRepository;
            _cardRepository = cardRepository;
            _cardService = cardService;
            _retrospectiveRepository = retrospectiveRepository;
            _boardLock = boardLock;
            _localizer = localizer;
        }

        public async ValueTask<Result<bool>> Handle(DeleteSprintCommand request, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(_currentUserService.UserId))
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

            // FR-625
            if (sprint.Status != SprintStatus.Idle)
            {
                return await Result<bool>.FailAsync(_localizer[SprintLifecycleMessages.OnlyIdleDeletes], ResultCode.Conflict);
            }

            // FR-626, read under the lock so that issues a competing completion moved here are included (FR-614).
            var issues = await _cardRepository.GetSprintIssues(sprint.Id);

            var toBacklog = issues.Where(issue => issue.Status != CardStatus.Archived).Select(issue => issue.Id).ToList();
            if (toBacklog.Count > 0)
            {
                var moved = await _cardService.MoveCardsToBacklog(sprint.BoardId, toBacklog);
                if (!moved.Succeeded)
                {
                    return await Result<bool>.FailAsync(moved.Messages);
                }
            }

            var archived = issues.Where(issue => issue.Status == CardStatus.Archived).ToList();
            if (archived.Count > 0)
            {
                archived.ForEach(issue => issue.SprintId = null);
                await _cardRepository.UpdateRange(archived);
            }

            var retrospective = await _retrospectiveRepository.GetBySprint(sprint.Id);
            if (retrospective != null)
            {
                retrospective.SprintId = null;
                await _retrospectiveRepository.Update(retrospective);
            }

            if (await _sprintRepository.Delete(sprint) <= 0)
            {
                return await Result<bool>.FailAsync(_localizer["Operation failed"]);
            }

            await transaction.CommitAsync();

            return await Result<bool>.SuccessAsync(true, _localizer[SprintLifecycleMessages.Deleted]);
        }
    }
}
