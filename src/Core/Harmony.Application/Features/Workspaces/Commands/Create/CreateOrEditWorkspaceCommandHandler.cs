using Harmony.Application.Contracts.Repositories;
using Harmony.Shared.Wrapper;
using Mediator;
using Harmony.Domain.Entities;
using Microsoft.Extensions.Localization;
using Harmony.Application.Contracts.Services;
using Harmony.Application.DTO;
using Harmony.Application.Mappings.Management;
using Harmony.Application.Authorization;

namespace Harmony.Application.Features.Workspaces.Commands.Create
{
    /// <summary>
    /// Handler for creating workspace
    /// </summary>
    public class CreateOrEditWorkspaceCommandHandler : IRequestHandler<CreateOrEditWorkspaceCommand, Result<WorkspaceDto>>
    {
        private readonly IWorkspaceRepository _workspaceRepository;
        private readonly IUserWorkspaceRepository _userWorkspaceRepository;
        private readonly ICurrentUserService _currentUserService;
        private readonly IStringLocalizer<CreateOrEditWorkspaceCommandHandler> _localizer;

        public CreateOrEditWorkspaceCommandHandler(IWorkspaceRepository workspaceRepository,
            IUserWorkspaceRepository userWorkspaceRepository,
            ICurrentUserService currentUserService,
            IStringLocalizer<CreateOrEditWorkspaceCommandHandler> localizer)
        {
            _workspaceRepository = workspaceRepository;
            _userWorkspaceRepository = userWorkspaceRepository;
            _currentUserService = currentUserService;
            _localizer = localizer;
        }
        public async ValueTask<Result<WorkspaceDto>> Handle(CreateOrEditWorkspaceCommand request, CancellationToken cancellationToken)
        {
            var userId = _currentUserService.UserId;

            if (string.IsNullOrEmpty(userId))
            {
                return await Result<WorkspaceDto>.FailAsync(_localizer["Login required to complete this operator"]);
            }

            if (request.WorkspaceId.HasValue)
            {
                var workspaceDb = await _workspaceRepository.GetAsync(request.WorkspaceId.Value);

                if (workspaceDb != null)
                {
                    workspaceDb.Name = request.Name.Trim();
                    workspaceDb.Description = request.Description.Trim();
                    workspaceDb.IsPublic = request.IsPublic;

                    var updateResult = await _workspaceRepository.Update(workspaceDb);

                    if (updateResult > 0)
                    {
                        var result = ManagementMapper.ToWorkspaceDto(workspaceDb);

                        return await Result<WorkspaceDto>.SuccessAsync(result, _localizer["Workspace updated"]);
                    }

                    return await Result<WorkspaceDto>.FailAsync(_localizer["Operation failed"]);
                }

                // An ID that names no active workspace is an edit of nothing: it never creates one (spec #27, FR-213).
                return await Result<WorkspaceDto>.FailAsync(_localizer[AccessMessages.NotFound], ResultCode.NotFound);
            }

            var workspace = new Workspace()
            {
                Name = request.Name.Trim(),
                Description = request?.Description.Trim(),
                UserId = userId,
                IsPublic = request.IsPublic,
            };

            await _workspaceRepository.AddAsync(workspace);

            var userWorkspace = new UserWorkspace()
            {
                UserId = userId,
                WorkspaceId = workspace.Id
            };

            var dbResult = await _userWorkspaceRepository.CreateAsync(userWorkspace);

            if (dbResult > 0)
            {
                var result = ManagementMapper.ToWorkspaceDto(workspace);

                return await Result<WorkspaceDto>.SuccessAsync(result, _localizer["Workspace created"]);
            }

            return await Result<WorkspaceDto>.FailAsync(_localizer["Operation failed"]);
        }
    }
}
