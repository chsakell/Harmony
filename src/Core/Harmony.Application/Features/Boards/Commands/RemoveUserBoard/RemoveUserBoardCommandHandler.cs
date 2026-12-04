using Harmony.Application.Contracts.Repositories;
using Harmony.Application.Authorization;
using Harmony.Application.Contracts.Services.Authorization;
using Harmony.Domain.Enums;
using Harmony.Shared.Wrapper;
using Mediator;
using Microsoft.Extensions.Localization;
using Harmony.Application.Contracts.Services;
using Harmony.Application.Constants;
using Harmony.Application.Contracts.Messaging;
using Harmony.Shared.Utilities;
using Harmony.Application.Notifications.Email;
using Harmony.Application.Configurations;
using Microsoft.Extensions.Options;

namespace Harmony.Application.Features.Boards.Commands.RemoveUserBoard
{
    /// <summary>
    /// Handler for removing a member for a board
    /// </summary>
    public class RemoveUserBoardCommandHandler : IRequestHandler<RemoveUserBoardCommand, Result<RemoveUserBoardResponse>>
    {
        private readonly IUserBoardRepository _userBoardRepository;
        private readonly ICurrentUserService _currentUserService;
        private readonly INotificationsPublisher _notificationsPublisher;
        private readonly IBoardRepository _boardRepository;
        private readonly IOptions<AppEndpointConfiguration> _endpointsConfiguration;
        private readonly ICacheService _cacheService;
        private readonly IResourceAccessService _resourceAccessService;
        private readonly IStringLocalizer<RemoveUserBoardCommandHandler> _localizer;

        public RemoveUserBoardCommandHandler(IUserBoardRepository userBoardRepository,
            ICurrentUserService currentUserService,
            INotificationsPublisher notificationsPublisher,
            IBoardRepository boardRepository,
            IOptions<AppEndpointConfiguration> endpointsConfiguration,
            ICacheService cacheService,
            IResourceAccessService resourceAccessService,
            IStringLocalizer<RemoveUserBoardCommandHandler> localizer)
        {
            _cacheService = cacheService;
            _resourceAccessService = resourceAccessService;
            _userBoardRepository = userBoardRepository;
            _currentUserService = currentUserService;
            _notificationsPublisher = notificationsPublisher;
            _boardRepository = boardRepository;
            _endpointsConfiguration = endpointsConfiguration;
            _localizer = localizer;
        }
        public async ValueTask<Result<RemoveUserBoardResponse>> Handle(RemoveUserBoardCommand request, CancellationToken cancellationToken)
        {
            var userId = _currentUserService.UserId;

            if (string.IsNullOrEmpty(userId))
            {
                return await Result<RemoveUserBoardResponse>.FailAsync(_localizer["Login required to complete this operator"]);
            }

            // #30: a retrospective board's access comes from its parent board (FR-209), so it has no members of its own.
            if ((await _resourceAccessService.GetBoardAccessAsync(request.BoardId, userId))?.ParentBoardId is not null)
            {
                return await Result<RemoveUserBoardResponse>.FailAsync(_localizer[AccessMessages.MembersOnParentBoard], ResultCode.UnauthorisedAccess);
            }

            var userBoard = await _userBoardRepository.GetUserBoard(request.BoardId, request.UserId);

            if (userBoard == null)
            {
                return await Result<RemoveUserBoardResponse>.FailAsync(_localizer["User doesn't belong to board"]);
            }

            // A board keeps at least one Admin (spec #27, FR-225).
            if (userBoard.Access == UserBoardAccess.Admin && await _userBoardRepository.CountAdminsAsync(request.BoardId) <= 1)
            {
                return await Result<RemoveUserBoardResponse>.FailAsync(_localizer[AccessMessages.LastBoardAdmin], ResultCode.Conflict);
            }

            var dbResult = await _userBoardRepository.Delete(userBoard);

            if (dbResult > 0)
            {
                // The member list shows the change on its next read (spec #27, FR-243).
                await _cacheService.RemoveAsync(CacheKeys.BoardMembers(request.BoardId), cancellationToken);

                var board = await _boardRepository.GetAsync(request.BoardId);

                var slug = StringUtilities.SlugifyString(board.Title.ToString());

                var boardUrl = $"{_endpointsConfiguration.Value.FrontendUrl}/boards/{board.Id}/{slug}/";

                await _notificationsPublisher
                    .PublishEmailNotificationAsync(new MemberRemovedFromBoardNotification(request.BoardId, request.UserId, boardUrl));

                var result = new RemoveUserBoardResponse(request.BoardId, userBoard.UserId);

                return await Result<RemoveUserBoardResponse>.SuccessAsync(result, _localizer["User removed from board"]);
            }

            return await Result<RemoveUserBoardResponse>.FailAsync(_localizer["Operation failed"]);
        }
    }
}
