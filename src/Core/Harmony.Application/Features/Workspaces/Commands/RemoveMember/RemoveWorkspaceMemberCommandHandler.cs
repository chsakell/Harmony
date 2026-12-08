using Harmony.Application.Contracts.Repositories;
using Harmony.Application.Authorization;
using Harmony.Domain.Entities;
using Harmony.Shared.Wrapper;
using Mediator;
using Microsoft.Extensions.Localization;
using Harmony.Application.Contracts.Persistence;
using Harmony.Application.Contracts.Services;
using Harmony.Application.Constants;
using Harmony.Application.Contracts.Messaging;
using Harmony.Shared.Utilities;
using Harmony.Application.Notifications.Email;

namespace Harmony.Application.Features.Workspaces.Commands.RemoveMember
{
    /// <summary>
    /// Handler for removing a workspace member
    /// </summary>
    public class RemoveWorkspaceMemberCommandHandler : IRequestHandler<RemoveWorkspaceMemberCommand, Result<bool>>
    {
        private readonly IUserWorkspaceRepository _userWorkspaceRepository;
        private readonly ICurrentUserService _currentUserService;
        private readonly IWorkspaceRepository _workspaceRepository;
        private readonly INotificationsPublisher _notificationsPublisher;
        private readonly ICacheService _cacheService;
        private readonly IWorkspaceLock _workspaceLock;
        private readonly IStringLocalizer<RemoveWorkspaceMemberCommandHandler> _localizer;

        public RemoveWorkspaceMemberCommandHandler(IUserWorkspaceRepository userWorkspaceRepository,
            ICurrentUserService currentUserService,
            IWorkspaceRepository workspaceRepository,
            INotificationsPublisher notificationsPublisher,
            ICacheService cacheService,
            IWorkspaceLock workspaceLock,
            IStringLocalizer<RemoveWorkspaceMemberCommandHandler> localizer)
        {
            _userWorkspaceRepository = userWorkspaceRepository;
            _currentUserService = currentUserService;
            _workspaceRepository = workspaceRepository;
            _notificationsPublisher = notificationsPublisher;
            _cacheService = cacheService;
            _workspaceLock = workspaceLock;
            _localizer = localizer;
        }
        public async ValueTask<Result<bool>> Handle(RemoveWorkspaceMemberCommand request, CancellationToken cancellationToken)
        {
            var userId = _currentUserService.UserId;

            if (string.IsNullOrEmpty(userId))
            {
                return await Result<bool>.FailAsync(_localizer["Login required to complete this operator"]);
            }

            Workspace workspace;
            IReadOnlyList<Guid> boards;

            // The workspace and its memberships are read, checked and removed under the workspace lock, so a competing
            // member change in the workspace waits and then checks the stored result (spec #35, FR-501, FR-502). The lock
            // comes before the workspace read, so its status and creator are read under it too.
            await using (var transaction = await _workspaceLock.BeginAsync(request.WorkspaceId, cancellationToken))
            {
                workspace = await _workspaceRepository.GetAsync(request.WorkspaceId);

                // The authorization step (ResourceAccessService.GetWorkspaceAccessAsync) reads a workspace whatever its status, but
                // GetAsync reads only active ones. An inactive one is answered as not there, as an edit of it is
                // (spec #27, FR-213), and nothing changes (#34).
                if (workspace == null)
                {
                    return await Result<bool>.FailAsync(_localizer[AccessMessages.NotFound], ResultCode.NotFound);
                }

                // The creator stays in their workspace (spec #27, FR-232).
                if (workspace.UserId == request.UserId)
                {
                    return await Result<bool>.FailAsync(_localizer[AccessMessages.WorkspaceCreatorStays], ResultCode.Conflict);
                }

                // No board of the workspace is left without an Admin; the message names no board (FR-234).
                var boardsWithOnlyAdmin = await _userWorkspaceRepository.CountBoardsWithOnlyAdminAsync(request.WorkspaceId, request.UserId);
                if (boardsWithOnlyAdmin > 0)
                {
                    var message = boardsWithOnlyAdmin == 1 ? AccessMessages.BoardWithoutAdmin : AccessMessages.BoardsWithoutAdmin;
                    return await Result<bool>.FailAsync(_localizer[message, boardsWithOnlyAdmin], ResultCode.Conflict);
                }

                // The user also leaves every board of the workspace (FR-233). Only today's single email is sent.
                boards = await _userWorkspaceRepository.RemoveMemberWithBoardMembershipsAsync(request.WorkspaceId, request.UserId);

                if (boards != null)
                {
                    await transaction.CommitAsync();
                }
            }

            // The cache and the email run after the commit, outside the lock (NFR-504). The removal is stored, so they no
            // longer observe the request's token: a cancelled request still evicts and emails.
            if (boards != null)
            {
                // Each board the user left shows it in its member list on the next read (spec #27, FR-243).
                foreach (var boardId in boards)
                {
                    await _cacheService.RemoveAsync(CacheKeys.BoardMembers(boardId), CancellationToken.None);
                }

                var slug = StringUtilities.SlugifyString(workspace.Name);
                var workspaceUrl = $"/workspaces/{workspace.Id}/{slug}";

                await _notificationsPublisher
                    .PublishEmailNotificationAsync(new MemberRemovedFromWorkspaceNotification(request.WorkspaceId, request.UserId, workspaceUrl));

                return await Result<bool>.SuccessAsync(true, _localizer["User Removed from workspace"]);
            }

            return await Result<bool>.FailAsync(_localizer["Operation failed"]);
        }
    }
}
