using AutoMapper;
using Harmony.Application.Contracts.Repositories;
using Harmony.Application.Contracts.Services;
using Harmony.Application.Contracts.Services.Management;
using Harmony.Shared.Wrapper;
using MediatR;
using Microsoft.Extensions.Localization;

namespace Harmony.Application.Features.Workspaces.Queries.GetWorkspaceBoards
{
    public class GetWorkspaceBoardsHandler : IRequestHandler<GetWorkspaceBoardsQuery, IResult<List<GetWorkspaceBoardResponse>>>
    {
        private readonly IWorkspaceRepository _workspaceRepository;
        private readonly ICurrentUserService _currentUserService;
        private readonly IStringLocalizer<GetWorkspaceBoardsHandler> _localizer;
        private readonly IMapper _mapper;
        private readonly IBoardService _boardService;

        public GetWorkspaceBoardsHandler(IWorkspaceRepository workspaceRepository,
            ICurrentUserService currentUserService,
            IStringLocalizer<GetWorkspaceBoardsHandler> localizer,
            IMapper mapper,
            IBoardService boardService)
        {
            _workspaceRepository = workspaceRepository;
            _currentUserService = currentUserService;
            _localizer = localizer;
            _mapper = mapper;
            _boardService = boardService;
        }

        public async Task<IResult<List<GetWorkspaceBoardResponse>>> Handle(GetWorkspaceBoardsQuery request, CancellationToken cancellationToken)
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

            var result = _mapper.Map<List<GetWorkspaceBoardResponse>>(workspaceBoards);

            return await Result<List<GetWorkspaceBoardResponse>>.SuccessAsync(result);
        }
    }
}
