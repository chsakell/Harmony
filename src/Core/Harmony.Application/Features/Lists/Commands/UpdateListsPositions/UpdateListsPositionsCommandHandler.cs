using Harmony.Application.Contracts.Repositories;
using Harmony.Shared.Wrapper;
using Mediator;
using Microsoft.Extensions.Localization;
using Harmony.Application.Contracts.Services;
using Harmony.Application.Mappings.Management;
using Harmony.Application.Features.Boards.Commands.Create;
using Harmony.Application.Constants;
using Harmony.Application.Contracts.Messaging;
using Harmony.Application.Notifications;
using Harmony.Domain.Enums;

namespace Harmony.Application.Features.Lists.Commands.UpdateListsPositions
{
    public class UpdateListsPositionsCommandHandler : IRequestHandler<UpdateListsPositionsCommand, Result<UpdateListsPositionsResponse>>
    {
        private readonly IBoardListRepository _boardListRepository;
        private readonly ICurrentUserService _currentUserService;
        private readonly INotificationsPublisher _notificationsPublisher;
        private readonly IStringLocalizer<CreateBoardCommandHandler> _localizer;

        public UpdateListsPositionsCommandHandler(IBoardListRepository boardListRepository,
            ICurrentUserService currentUserService,
            INotificationsPublisher notificationsPublisher,
            IStringLocalizer<CreateBoardCommandHandler> localizer)
        {
            _boardListRepository = boardListRepository;
            _currentUserService = currentUserService;
            _notificationsPublisher = notificationsPublisher;
            _localizer = localizer;
        }
        public async ValueTask<Result<UpdateListsPositionsResponse>> Handle(UpdateListsPositionsCommand request, CancellationToken cancellationToken)
        {
            var userId = _currentUserService.UserId;

            if (string.IsNullOrEmpty(userId))
            {
                return await Result<UpdateListsPositionsResponse>.FailAsync(_localizer["Login required to complete this operator"]);
            }

            var boardLists = await _boardListRepository.GetBoardLists(request.BoardId);

            foreach (var list in boardLists)
            {
                var newPosition = request.ListPositions[list.Id];
                list.Position = newPosition;
            }

            var dbResult = await _boardListRepository.UpdateRange(boardLists);

            if (dbResult > 0)
            {
                var result = ManagementMapper.ToUpdateListsPositionsResponse(request);

                var message = new BoardListsPositionsChangedMessage(request.BoardId, result.ListPositions);

                await _notificationsPublisher.PublishMessageAsync(message,
                    NotificationType.BoardListsPositionChanged, routingKey: BrokerConstants.RoutingKeys.SignalR);

                return await Result<UpdateListsPositionsResponse>.SuccessAsync(result, _localizer["List re ordered"]);
            }

            return await Result<UpdateListsPositionsResponse>.FailAsync(_localizer["Operation failed"]);
        }
    }
}
