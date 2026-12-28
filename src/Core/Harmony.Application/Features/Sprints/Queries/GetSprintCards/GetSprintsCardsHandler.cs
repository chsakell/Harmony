using Harmony.Application.Mappings.Management;
using Harmony.Application.Contracts.Repositories;
using Harmony.Application.Contracts.Services.Management;
using Harmony.Application.DTO;
using Harmony.Application.Extensions;
using Harmony.Application.Features.Sprints.Queries.GetSprintReports;
using Harmony.Application.Specifications.Cards;
using Harmony.Shared.Wrapper;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Harmony.Application.Features.Sprints.Queries.GetSprintCards
{
    public class GetSprintCardsQueryHandler : IRequestHandler<GetSprintCardsQuery,
            PaginatedResult<CardDto>>
    {
        private readonly IBoardService _boardService;
        private readonly ISprintRepository _sprintRepository;
        private readonly ICardRepository _cardRepository;
        private readonly ISprintService _sprintService;
        private readonly IStringLocalizer<GetSprintReportsHandler> _localizer;

        public GetSprintCardsQueryHandler(IBoardService boardService,
            ISprintRepository sprintRepository,
            ICardRepository cardRepository,
            ISprintService sprintService,
            IStringLocalizer<GetSprintReportsHandler> localizer)
        {
            _boardService = boardService;
            _sprintRepository = sprintRepository;
            _cardRepository = cardRepository;
            _sprintService = sprintService;
            _localizer = localizer;
        }

        public async ValueTask<PaginatedResult<CardDto>> Handle(GetSprintCardsQuery request,
            CancellationToken cancellationToken)
        {
            request.PageNumber = request.PageNumber == 0 ? 1 : request.PageNumber;
            request.PageSize = request.PageSize == 0 ? 10 : request.PageSize;

            var includes = new CardIncludes()
            {
                IssueType = true,
                BoardList = true
            };

            var filter = new SprintCardFilterSpecification(
                sprintId: request.SprintId,
                includes,
                status: request.Status,
                title: request.SearchTerm);

            var query = _cardRepository.Entities.Specify(filter);

            // The total of all matching issues, not of this page: the delete confirmation states it (spec #56, FR-631).
            var totalCount = await query.CountAsync(cancellationToken);

            var cards = await query
                .Skip((request.PageNumber - 1) * request.PageSize)
                .Take(request.PageSize)
                .ToListAsync(cancellationToken);

            var result = ManagementMapper.ToCardDtos(cards);

            return PaginatedResult<CardDto>
                .Success(result, totalCount, request.PageNumber, request.PageSize);
        }
    }
}
