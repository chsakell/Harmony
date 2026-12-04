using Harmony.Application.Mappings.Management;
using Harmony.Application.Contracts.Repositories;
using Harmony.Application.Contracts.Services;
using Harmony.Application.Contracts.Services.Management;
using Harmony.Shared.Wrapper;
using Mediator;
using Microsoft.Extensions.Localization;

namespace Harmony.Application.Features.Workspaces.Queries.GetWorkspaceBoards
{
    public class GetWorkspaceBoardsHandler : IRequestHandler<GetWorkspaceBoardsQuery, IResult<List<GetWorkspaceBoardResponse>>>
    {
        private readonly IWorkspaceRepository _workspaceRepository;
        private readonly ICurrentUserService _currentUserService;
        private readonly IStringLocalizer<GetWorkspaceBoardsHandler> _localizer;
        private readonly IBoardService _boardService;

        public GetWorkspaceBoardsHandler(IWorkspaceRepository workspaceRepository,
            ICurrentUserService currentUserService,
            IStringLocalizer<GetWorkspaceBoardsHandler> localizer,
            IBoardService boardService)
        {
            _workspaceRepository = workspaceRepository;
            _currentUserService = currentUserService;
            _localizer = localizer;
            _boardService = boardService;
        }

        public async ValueTask<IResult<List<GetWorkspaceBoardResponse>>> Handle(GetWorkspaceBoardsQuery request, CancellationToken cancellationToken)
        {
            var userId = _currentUserService.UserId;

            if (string.IsNullOrEmpty(userId))
            {
                return await Result<List<GetWorkspaceBoardResponse>>.FailAsync(_localizer["Login required to complete this operator"]);
            }

            var workspaceBoards = await _workspaceRepository.GetWorkspaceBoards(request.WorkspaceId);

            // Only the boards the member can see (spec #27, FR-211).
            var visibleBoards = (await _boardService.GetUserBoards(request.WorkspaceId, userId)).Select(board => board.Id).ToHashSet();
            workspaceBoards = workspaceBoards.Where(board => visibleBoards.Contains(board.Id)).ToList();

            var result = ManagementMapper.ToGetWorkspaceBoardResponses(workspaceBoards);

            return await Result<List<GetWorkspaceBoardResponse>>.SuccessAsync(result);
        }
    }
}
