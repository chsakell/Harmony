using Harmony.Application.Authorization;
using Harmony.Application.Contracts.Repositories;
using Harmony.Shared.Wrapper;
using Mediator;
using Microsoft.Extensions.Localization;
using Harmony.Application.Contracts.Services;
using Harmony.Application.Features.Workspaces.Commands.UpdateStatus;

namespace Harmony.Application.Features.Workspaces.Commands.Update
{
    /// <summary>
    /// Handler for creating workspace
    /// </summary>
    public class UpdateWorkspaceCommandHandler : IRequestHandler<UpdateWorkspaceStatusCommand, Result<bool>>
    {
        private readonly IWorkspaceRepository _workspaceRepository;
        private readonly ICurrentUserService _currentUserService;
        private readonly IStringLocalizer<UpdateWorkspaceCommandHandler> _localizer;

        public UpdateWorkspaceCommandHandler(IWorkspaceRepository workspaceRepository,
            ICurrentUserService currentUserService,
            IStringLocalizer<UpdateWorkspaceCommandHandler> localizer)
        {
            _workspaceRepository = workspaceRepository;
            _currentUserService = currentUserService;
            _localizer = localizer;
        }
        public async ValueTask<Result<bool>> Handle(UpdateWorkspaceStatusCommand request, CancellationToken cancellationToken)
        {
            var userId = _currentUserService.UserId;

            if (string.IsNullOrEmpty(userId))
            {
                return await Result<bool>.FailAsync(_localizer["Login required to complete this operator"]);
            }

            var workspace = await _workspaceRepository.GetAsync(request.Id);

            // The authorization step reads a workspace whatever its status, but GetAsync reads only active ones. An
            // inactive one is answered as not there, as the member calls (#34) and an edit (spec #27, FR-213) are, so an
            // archived workspace cannot be made active again here (#38).
            if (workspace == null)
            {
                return await Result<bool>.FailAsync(_localizer[AccessMessages.NotFound], ResultCode.NotFound);
            }

            workspace.Status = request.Status;

            var dbResult = await _workspaceRepository.Update(workspace);

            if (dbResult > 0)
            {
                return await Result<bool>.SuccessAsync(true, _localizer["Workspace status updated"]);
            }

            return await Result<bool>.FailAsync(_localizer["Operation failed"]);
        }
    }
}
