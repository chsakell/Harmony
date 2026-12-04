using Harmony.Application.Contracts.Repositories;
using Harmony.Application.Authorization;
using Harmony.Application.Contracts.Services.Authorization;
using Harmony.Domain.Enums;
using Harmony.Shared.Wrapper;
using Mediator;
using Microsoft.Extensions.Localization;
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
        private readonly IStringLocalizer<UpdateUserBoardAccessCommandHandler> _localizer;

        public UpdateUserBoardAccessCommandHandler(
            IUserBoardRepository userBoardRepository,
            ICurrentUserService currentUserService,
            ICacheService cacheService,
            IResourceAccessService resourceAccessService,
            IStringLocalizer<UpdateUserBoardAccessCommandHandler> localizer)
        {
            _cacheService = cacheService;
            _resourceAccessService = resourceAccessService;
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
            if ((await _resourceAccessService.GetBoardAccessAsync(request.BoardId, userId))?.ParentBoardId is not null)
            {
                return await Result<UpdateUserBoardAccessResponse>.FailAsync(_localizer[AccessMessages.MembersOnParentBoard], ResultCode.UnauthorisedAccess);
            }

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

            var dbResult = await _userBoardRepository.Update(userBoard);

            if (dbResult > 0)
            {
                // The member list shows the change on its next read (spec #27, FR-243).
                await _cacheService.RemoveAsync(CacheKeys.BoardMembers(request.BoardId), cancellationToken);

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
