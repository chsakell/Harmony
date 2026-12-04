using Harmony.Application.Mappings.Management;
using Harmony.Application.Contracts.Repositories;
using Harmony.Application.Contracts.Services;
using Harmony.Application.Features.Lists.Queries.GetBoardLists;
using Harmony.Shared.Wrapper;
using Mediator;
using Microsoft.Extensions.Localization;

namespace Harmony.Application.Features.Lists.Queries.LoadBoardList
{
    /// <summary>
    /// Handler for returning board lists
    /// </summary>
    public class GetBoardListsHandler : IRequestHandler<GetBoardListsQuery, IResult<List<GetBoardListResponse>>>
    {
        private readonly IBoardListRepository _boardListRepository;
        private readonly ICurrentUserService _currentUserService;
        private readonly IStringLocalizer<GetBoardListHandler> _localizer;

        public GetBoardListsHandler(IBoardListRepository boardListRepository,
            ICurrentUserService currentUserService,
            IStringLocalizer<GetBoardListHandler> localizer)
        {
            _boardListRepository = boardListRepository;
            _currentUserService = currentUserService;
            _localizer = localizer;
        }

        public async ValueTask<IResult<List<GetBoardListResponse>>> Handle(GetBoardListsQuery request, CancellationToken cancellationToken)
        {
            var userId = _currentUserService.UserId;

            if (string.IsNullOrEmpty(userId))
            {

                return await Result<List<GetBoardListResponse>>.FailAsync(_localizer["Login required to complete this operator"]);
            }

            var cards = await _boardListRepository.GetBoardLists(request.BoardId);

            var result = ManagementMapper.ToGetBoardListResponses(cards);


            return await Result<List<GetBoardListResponse>>.SuccessAsync(result);
        }
    }
}
