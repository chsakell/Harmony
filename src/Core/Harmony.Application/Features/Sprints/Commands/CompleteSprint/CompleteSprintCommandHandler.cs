using Harmony.Application.Contracts.Persistence;
using Harmony.Application.Contracts.Repositories;
using Harmony.Application.Contracts.Services;
using Harmony.Application.Contracts.Services.Management;
using Harmony.Domain.Entities;
using Harmony.Domain.Enums;
using Harmony.Shared.Wrapper;
using Mediator;
using Microsoft.Extensions.Localization;

namespace Harmony.Application.Features.Sprints.Commands.CompleteSprint
{
    /// <summary>
    /// Completes an Active sprint and moves its unfinished issues to one destination: the backlog, another open sprint of
    /// the board, or a new sprint (spec #56). Input refusals come first; then, under the board lock, the 409 rules in
    /// requirement order and the writes, in one transaction (ADR 2026-12-08). Any early return disposes the transaction
    /// without committing, so a refused or failed completion stores nothing (FR-613). Nothing but the database is called
    /// inside the lock (NFR-603).
    /// </summary>
    public class CompleteSprintCommandHandler : IRequestHandler<CompleteSprintCommand, Result<bool>>
    {
        private readonly ICurrentUserService _currentUserService;
        private readonly ISprintRepository _sprintRepository;
        private readonly IBoardRepository _boardRepository;
        private readonly ICardRepository _cardRepository;
        private readonly ICardService _cardService;
        private readonly IBoardLock _boardLock;
        private readonly TimeProvider _timeProvider;
        private readonly IStringLocalizer<CompleteSprintCommandHandler> _localizer;

        public CompleteSprintCommandHandler(ICurrentUserService currentUserService,
            ISprintRepository sprintRepository,
            IBoardRepository boardRepository,
            ICardRepository cardRepository,
            ICardService cardService,
            IBoardLock boardLock,
            TimeProvider timeProvider,
            IStringLocalizer<CompleteSprintCommandHandler> localizer)
        {
            _currentUserService = currentUserService;
            _sprintRepository = sprintRepository;
            _boardRepository = boardRepository;
            _cardRepository = cardRepository;
            _cardService = cardService;
            _boardLock = boardLock;
            _timeProvider = timeProvider;
            _localizer = localizer;
        }

        public async ValueTask<Result<bool>> Handle(CompleteSprintCommand request, CancellationToken cancellationToken)
        {
            var userId = _currentUserService.UserId;

            if (string.IsNullOrEmpty(userId))
            {
                return await Result<bool>.FailAsync(_localizer["Login required to complete this operator"]);
            }

            var existingDestinationId = request.ExistingDestinationId();
            var destinations = (request.MoveToBacklog ? 1 : 0) + (request.CreateNewSprint ? 1 : 0) + (existingDestinationId.HasValue ? 1 : 0);
            if (destinations > 1)
            {
                return await Result<bool>.FailAsync(_localizer[SprintLifecycleMessages.OneDestination]);
            }

            if (request.CreateNewSprint && (!request.NewSprintStartDate.HasValue || !request.NewSprintEndDate.HasValue
                || request.NewSprintStartDate.Value > request.NewSprintEndDate.Value))
            {
                return await Result<bool>.FailAsync(_localizer[SprintLifecycleMessages.NewSprintNeedsDates]);
            }

            await using var transaction = await _boardLock.BeginAsync(request.BoardId, cancellationToken);

            var sprint = await _sprintRepository.GetSprint(request.SprintId);
            if (sprint == null)
            {
                return await Conflict(SprintLifecycleMessages.SprintGone);
            }

            if (sprint.Status != SprintStatus.Active)
            {
                return await Conflict(SprintLifecycleMessages.OnlyActiveCompletes);
            }

            if (existingDestinationId.HasValue)
            {
                var destination = await _sprintRepository.GetSprint(existingDestinationId.Value);
                if (destination == null || destination.Id == sprint.Id || destination.Status == SprintStatus.Completed)
                {
                    return await Conflict(SprintLifecycleMessages.ChooseOpenDestination);
                }
            }

            var pendingCards = await _cardRepository.GetPendingSprintCards(sprint.Id);
            if (pendingCards.Any() && destinations == 0)
            {
                return await Conflict(SprintLifecycleMessages.ChooseDestination);
            }

            var board = await _boardRepository.GetBoardWithLists(request.BoardId);
            BoardList destinationList = null;
            if (pendingCards.Any() && !request.MoveToBacklog)
            {
                destinationList = board.Lists
                    .Where(list => list.Status == BoardListStatus.Active
                        && (list.CardStatus == BoardListCardStatus.TODO || list.CardStatus == BoardListCardStatus.IN_PROGRESS))
                    .OrderBy(list => list.Position)
                    .FirstOrDefault();

                if (destinationList == null)
                {
                    return await Conflict(SprintLifecycleMessages.NoOpenList);
                }
            }

            var destinationSprintId = existingDestinationId;
            if (request.CreateNewSprint)
            {
                var totalSprints = await _sprintRepository.CountSprints(request.BoardId);
                var newSprint = new Sprint
                {
                    Name = $"{board.Key} - Sprint {totalSprints + 1}",
                    BoardId = request.BoardId,
                    Status = SprintStatus.Idle,
                    StartDate = request.NewSprintStartDate,
                    EndDate = request.NewSprintEndDate,
                };

                if (await _sprintRepository.CreateAsync(newSprint) <= 0)
                {
                    return await Result<bool>.FailAsync(_localizer[SprintLifecycleMessages.NewSprintFailed]);
                }

                destinationSprintId = newSprint.Id;
            }

            if (pendingCards.Any())
            {
                var cardIds = pendingCards.Select(card => card.Id).ToList();
                var moveResult = request.MoveToBacklog
                    ? await _cardService.MoveCardsToBacklog(request.BoardId, cardIds)
                    : await _cardService.MoveCardsToSprint(request.BoardId, cardIds, destinationSprintId.Value, destinationList.Id);

                if (!moveResult.Succeeded)
                {
                    return await Result<bool>.FailAsync(moveResult.Messages);
                }
            }

            sprint.Status = SprintStatus.Completed;
            sprint.DateCompleted = _timeProvider.GetUtcNow().UtcDateTime;

            if (await _sprintRepository.Update(sprint) <= 0)
            {
                return await Result<bool>.FailAsync(_localizer["Operation failed"]);
            }

            await transaction.CommitAsync();

            return await Result<bool>.SuccessAsync(true, _localizer["Sprint has been completed"]);
        }

        private async Task<Result<bool>> Conflict(string message) =>
            await Result<bool>.FailAsync(_localizer[message], ResultCode.Conflict);
    }
}
