using Harmony.Application.Contracts.Repositories;
using Harmony.Application.Contracts.Services;
using Harmony.Application.Contracts.Services.Management;
using Harmony.Application.Features.Workspaces.Queries.GetBacklog;
using Harmony.Shared.Wrapper;
using Mediator;
using Microsoft.Extensions.Localization;

namespace Harmony.Application.Features.Boards.Queries.GetBacklog
{
    public class GetBacklogHandler : IRequestHandler<GetBacklogQuery, PaginatedResult<GetBacklogItemResponse>>
    {
        private readonly ICardService _cardService;
        private readonly ICurrentUserService _currentUserService;
        private readonly ICardRepository _cardRepository;
        private readonly IStringLocalizer<GetBacklogHandler> _localizer;

        public GetBacklogHandler(ICardService cardService,
            ICurrentUserService currentUserService,
            ICardRepository cardRepository,
            IStringLocalizer<GetBacklogHandler> localizer)
        {
            _cardService = cardService;
            _currentUserService = currentUserService;
            _cardRepository = cardRepository;
            _localizer = localizer;
        }

        public async ValueTask<PaginatedResult<GetBacklogItemResponse>> Handle(GetBacklogQuery request, CancellationToken cancellationToken)
        {
            request.PageNumber = request.PageNumber == 0 ? 1 : request.PageNumber;
            request.PageSize = request.PageSize == 0 ? 10 : request.PageSize;

            var totalBacklogItems =
                await _cardRepository.CountBacklogCards(request.BoardId);

            var result = await _cardService.SearchBacklog(request.BoardId,
                 request.SearchTerm, request.PageNumber, request.PageSize);

            return PaginatedResult<GetBacklogItemResponse>
                .Success(result, totalBacklogItems, request.PageNumber, request.PageSize);
        }
    }
}
