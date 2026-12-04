using Harmony.Shared.Wrapper;
using Mediator;
using Microsoft.Extensions.Localization;
using Harmony.Application.Contracts.Services;
using Harmony.Application.DTO;
using Harmony.Application.Mappings.Management;
using Harmony.Application.Contracts.Services.Management;

namespace Harmony.Application.Features.Cards.Commands.ReactivateCards
{
    /// <summary>
    /// Handler for moving cards from backlog to sprints
    /// </summary>
    public class ReactivateCardsCommandHandler : IRequestHandler<ReactivateCardsCommand, IResult<List<CardDto>>>
    {
        private readonly ICurrentUserService _currentUserService;
        private readonly ICardService _cardService;
        private readonly IStringLocalizer<ReactivateCardsCommandHandler> _localizer;

        public ReactivateCardsCommandHandler(ICurrentUserService currentUserService,
            ICardService cardService,
            IStringLocalizer<ReactivateCardsCommandHandler> localizer)
        {
            _currentUserService = currentUserService;
            _cardService = cardService;
            _localizer = localizer;
        }
        public async ValueTask<IResult<List<CardDto>>> Handle(ReactivateCardsCommand request, CancellationToken cancellationToken)
        {
            var userId = _currentUserService.UserId;

            if (string.IsNullOrEmpty(userId))
            {
                return await Result<List<CardDto>>.FailAsync(_localizer["Login required to complete this operator"]);
            }

            var operationResult = await _cardService.ReactivateCards(request.BoardId, request.Cards, request.BoardListId);

            if (operationResult.Succeeded)
            {
                var result = ManagementMapper.ToCardDtos(operationResult.Data);

                return await Result<List<CardDto>>.SuccessAsync(result, "Cards moved successfully");
            }

            return await Result<List<CardDto>>.FailAsync(_localizer["Operation failed"]);
        }
    }
}
