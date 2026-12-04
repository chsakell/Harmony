using Harmony.Application.Contracts.Repositories;
using Harmony.Shared.Wrapper;
using Mediator;
using Harmony.Domain.Entities;
using Microsoft.Extensions.Localization;
using Harmony.Application.Contracts.Services;
using Harmony.Application.Constants;
using Harmony.Application.Features.Boards.Queries.GetBoardUsers;
using Harmony.Application.Authorization;
using Harmony.Application.Contracts.Services.Authorization;
using Harmony.Application.Contracts.Messaging;
using Harmony.Shared.Utilities;
using Harmony.Application.Notifications.Email;
using Harmony.Application.Configurations;
using Microsoft.Extensions.Options;

namespace Harmony.Application.Features.Boards.Commands.AddUserBoard
{
    /// <summary>
    /// Handler for adding a user to a board
    /// </summary>
    public class AddUserBoardCommandHandler : IRequestHandler<AddUserBoardCommand, Result<UserBoardResponse>>
    {
        private readonly IUserBoardRepository _userBoardRepository;
        private readonly IResourceAccessService _resourceAccessService;
        private readonly ICurrentUserService _currentUserService;
        private readonly IBoardRepository _boardRepository;
        private readonly IOptions<AppEndpointConfiguration> _endpointsConfiguration;
        private readonly INotificationsPublisher _notificationsPublisher;
        private readonly ICacheService _cacheService;
        private readonly IStringLocalizer<AddUserBoardCommandHandler> _localizer;

        public AddUserBoardCommandHandler(IUserBoardRepository userBoardRepository,
            IResourceAccessService resourceAccessService,
            ICurrentUserService currentUserService,
            IBoardRepository boardRepository,
            IOptions<AppEndpointConfiguration> endpointsConfiguration,
            INotificationsPublisher notificationsPublisher,
            ICacheService cacheService,
            IStringLocalizer<AddUserBoardCommandHandler> localizer)
        {
            _cacheService = cacheService;
            _userBoardRepository = userBoardRepository;
            _resourceAccessService = resourceAccessService;
            _currentUserService = currentUserService;
            _boardRepository = boardRepository;
            _endpointsConfiguration = endpointsConfiguration;
            _notificationsPublisher = notificationsPublisher;
            _localizer = localizer;
        }
        public async ValueTask<Result<UserBoardResponse>> Handle(AddUserBoardCommand request, CancellationToken cancellationToken)
        {
            var userId = _currentUserService.UserId;

            if (string.IsNullOrEmpty(userId))
            {
                return await Result<UserBoardResponse>.FailAsync(_localizer["Login required to complete this operator"]);
            }

            // #30: a retrospective board's access comes from its parent board (FR-209), so it has no members of its own.
            if ((await _resourceAccessService.GetBoardAccessAsync(request.BoardId, userId))?.ParentBoardId is not null)
            {
                return await Result<UserBoardResponse>.FailAsync(_localizer[AccessMessages.MembersOnParentBoard], ResultCode.UnauthorisedAccess);
            }

            var userBoard = await _userBoardRepository.GetUserBoard(request.BoardId, request.UserId);

            if (userBoard != null)
            {
                return await Result<UserBoardResponse>.FailAsync(_localizer["User has already access to the board"]);
            }

            // Only the workspace's members can be added; only its creator brings new people in (spec #27, FR-224).
            var board = await _boardRepository.GetAsync(request.BoardId);
            var workspaceAccess = await _resourceAccessService.GetWorkspaceAccessAsync(board.WorkspaceId, request.UserId);

            if (workspaceAccess is null || !(workspaceAccess.IsMember || workspaceAccess.IsCreator))
            {
                return await Result<UserBoardResponse>.FailAsync(_localizer[AccessMessages.AskWorkspaceCreator], ResultCode.UnauthorisedAccess);
            }

            userBoard = new UserBoard()
            {
                UserId = request.UserId,
                BoardId = request.BoardId,
                Access = request.Access
            };

            var dbResult = await _userBoardRepository.CreateAsync(userBoard);

            if (dbResult > 0)
            {
                // The member list shows the change on its next read (spec #27, FR-243).
                await _cacheService.RemoveAsync(CacheKeys.BoardMembers(request.BoardId), cancellationToken);

                var slug = StringUtilities.SlugifyString(board.Title.ToString());

                var boardUrl = $"{_endpointsConfiguration.Value.FrontendUrl}/boards/{board.Id}/{slug}/";

                await _notificationsPublisher
                    .PublishEmailNotificationAsync(new MemberAddedToBoardNotification(request.BoardId, request.UserId, boardUrl));

                var user = await _userBoardRepository.GetBoardAccessMember(request.BoardId, request.UserId);

                return await Result<UserBoardResponse>.SuccessAsync(user, _localizer["User added to board"]);
            }

            return await Result<UserBoardResponse>.FailAsync(_localizer["Operation failed"]);
        }
    }
}
