using Harmony.Application.Contracts.Repositories;
using Harmony.Application.Authorization;
using Harmony.Application.Contracts.Services.Authorization;
using Harmony.Domain.Enums;
using Harmony.Shared.Wrapper;
using Mediator;
using Microsoft.Extensions.Localization;
using Harmony.Application.Contracts.Persistence;
using Harmony.Application.Contracts.Services;
using Harmony.Application.Constants;
using Harmony.Application.Features.Boards.Commands.UpdateUserBoardAccess;

namespace Harmony.Application.Features.Boards.Commands.SetUserBoardAccess
{
    /// <summary>
    /// Handler to assign access level to a board member
    /// </summary>
    public class UpdateUserBoardAccessCommandHandler : IRequestHandler<UpdateUserBoardAccessCommand, Result<UpdateUserBoardAccessResponse>>
    {
        private readonly IUserBoardRepository _userBoardRepository;
        private readonly ICurrentUserService _currentUserService;
        private readonly ICacheService _cacheService;
        private readonly IResourceAccessService _resourceAccessService;
        private readonly IWorkspaceLock _workspaceLock;
        private readonly IStringLocalizer<UpdateUserBoardAccessCommandHandler> _localizer;

        public UpdateUserBoardAccessCommandHandler(
            IUserBoardRepository userBoardRepository,
            ICurrentUserService currentUserService,
            ICacheService cacheService,
            IResourceAccessService resourceAccessService,
            IWorkspaceLock workspaceLock,
            IStringLocalizer<UpdateUserBoardAccessCommandHandler> localizer)
        {
            _cacheService = cacheService;
            _resourceAccessService = resourceAccessService;
            _workspaceLock = workspaceLock;
            _userBoardRepository = userBoardRepository;
            _currentUserService = currentUserService;
            _localizer = localizer;
        }

        public async ValueTask<Result<UpdateUserBoardAccessResponse>> Handle(UpdateUserBoardAccessCommand request, CancellationToken cancellationToken)
        {
            var userId = _currentUserService.UserId;

            if (string.IsNullOrEmpty(userId))
            {
                return await Result<UpdateUserBoardAccessResponse>.FailAsync(_localizer["Login required to complete this operator"]);
            }

            // #30: a retrospective board's access comes from its parent board (FR-209), so it has no members of its own.
            var facts = await _resourceAccessService.GetBoardAccessAsync(request.BoardId, userId);
            if (facts?.ParentBoardId is not null)
            {
                return await Result<UpdateUserBoardAccessResponse>.FailAsync(_localizer[AccessMessages.MembersOnParentBoard], ResultCode.UnauthorisedAccess);
            }

            // Facts are null only for an unknown board, which the authorization step refuses first; it has no members.
            if (facts is null)
            {
                return await Result<UpdateUserBoardAccessResponse>.FailAsync(_localizer["User isn't member of the board"]);
            }

            int dbResult;

            // The membership is read, checked and stored under the workspace lock, so a competing member change in the
            // workspace waits and then checks the stored result (spec #35, FR-501, FR-502). No endpoint moves a board
            // between workspaces, so the workspace read above stays right.
            await using (var transaction = await _workspaceLock.BeginAsync(facts.WorkspaceId, cancellationToken))
            {
                var userBoard = await _userBoardRepository.GetUserBoard(request.BoardId, request.UserId);

                if (userBoard == null)
                {
                    return await Result<UpdateUserBoardAccessResponse>.FailAsync(_localizer["User isn't member of the board"]);
                }

                // A board keeps at least one Admin (spec #27, FR-225).
                if (userBoard.Access == UserBoardAccess.Admin && request.Access != UserBoardAccess.Admin
                    && await _userBoardRepository.CountAdminsAsync(request.BoardId) <= 1)
                {
                    return await Result<UpdateUserBoardAccessResponse>.FailAsync(_localizer[AccessMessages.LastBoardAdmin], ResultCode.Conflict);
                }

                userBoard.Access = request.Access;

                dbResult = await _userBoardRepository.Update(userBoard);

                if (dbResult > 0)
                {
                    await transaction.CommitAsync();
                }
            }

            // The cache and the response read run after the commit, outside the lock (NFR-504). The change is stored, so
            // they no longer observe the request's token: a cancelled request still evicts the member list (FR-243).
            if (dbResult > 0)
            {
                // The member list shows the change on its next read (spec #27, FR-243).
                await _cacheService.RemoveAsync(CacheKeys.BoardMembers(request.BoardId), CancellationToken.None);

                var user = await _userBoardRepository.GetBoardAccessMember(request.BoardId, request.UserId);

                var result = new UpdateUserBoardAccessResponse()
                {
                    UserId = request.UserId,
                    BoardId = request.BoardId,
                    Access = request.Access,
                    FullName = $"{user.FullName}"
                };

                return await Result<UpdateUserBoardAccessResponse>
                    .SuccessAsync(result, _localizer[$"{user.UserName} access level changed to {request.Access}"]);
            }

            return await Result<UpdateUserBoardAccessResponse>.FailAsync(_localizer["Operation failed"]);
        }
    }
}
