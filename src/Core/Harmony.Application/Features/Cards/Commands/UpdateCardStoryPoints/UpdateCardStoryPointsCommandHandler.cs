using Harmony.Application.Contracts.Repositories;
using Harmony.Shared.Wrapper;
using Mediator;
using Microsoft.Extensions.Localization;
using Harmony.Application.Contracts.Services;
using Harmony.Application.Contracts.Services.Management;
using Harmony.Application.Constants;
using Harmony.Application.Contracts.Messaging;
using Harmony.Application.Notifications;
using Harmony.Domain.Enums;

namespace Harmony.Application.Features.Cards.Commands.UpdateCardStoryPoints;

public class UpdateCardStoryPointsCommandHandler : IRequestHandler<UpdateCardStoryPointsCommand, Result<bool>>
{
    private readonly ICardService _cardService;
    private readonly ICardRepository _cardRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly INotificationsPublisher _notificationsPublisher;
    private readonly IStringLocalizer<UpdateCardStoryPointsCommandHandler> _localizer;

    public UpdateCardStoryPointsCommandHandler(ICardService cardService,
        ICardRepository cardRepository,
        ICurrentUserService currentUserService,
        INotificationsPublisher notificationsPublisher,
        IStringLocalizer<UpdateCardStoryPointsCommandHandler> localizer)
    {
        _cardService = cardService;
        _cardRepository = cardRepository;
        _currentUserService = currentUserService;
        _notificationsPublisher = notificationsPublisher;
        _localizer = localizer;
    }
    public async ValueTask<Result<bool>> Handle(UpdateCardStoryPointsCommand request, CancellationToken cancellationToken)
    {
        var userId = _currentUserService.UserId;

        if (string.IsNullOrEmpty(userId))
        {
            return await Result<bool>.FailAsync(_localizer["Login required to complete this operator"]);
        }

        var card = await _cardRepository.Get(request.CardId);

        var canUpdateStoryPoints = await _cardService
            .CanUpdateStoryPoints(request.BoardId, request.CardId, card.IssueTypeId);

        if (!canUpdateStoryPoints)
        {
            return await Result<bool>
                .FailAsync($"There's an active 'Sum up story points' automation: {Environment.NewLine}" +
                $"Set the story points at the subtask level to update the parent story points or " +
                $"remove the specific issue type from the automation");
        }

        card.StoryPoints = request.StoryPoints;

        // commit all the changes
        var updateResult = await _cardRepository.Update(card);

        if (updateResult > 0)
        {
            var message = new CardStoryPointsChangedMessage(
                request.BoardId, card.Id,
                card.StoryPoints,
                card.ParentCardId);

            await _notificationsPublisher.PublishMessageAsync(message,
                NotificationType.CardStoryPointsChanged, routingKey: BrokerConstants.RoutingKeys.Notifications);

            return await Result<bool>.SuccessAsync(true, _localizer["Story points updated"]);
        }

        return await Result<bool>.FailAsync(_localizer["Operation failed"]);
    }
}
