using Harmony.Application.Mappings.Management;
using Harmony.Application.Contracts.Repositories;
using Harmony.Application.DTO;
using Harmony.Application.Extensions;
using Harmony.Application.Specifications.Cards;
using Harmony.Shared.Wrapper;
using Mediator;
using Microsoft.EntityFrameworkCore;
using System.Linq.Dynamic.Core;

namespace Harmony.Application.Features.Boards.Queries.GetWorkItems
{
    public class GetWorkItemsHandler : IRequestHandler<GetWorkItemsQuery, PaginatedResult<CardDto>>
    {
        private readonly ICardRepository _cardRepository;

        public GetWorkItemsHandler(ICardRepository cardRepository)
        {
            _cardRepository = cardRepository;
        }

        public async ValueTask<PaginatedResult<CardDto>> Handle(GetWorkItemsQuery request, CancellationToken cancellationToken)
        {
            request.PageNumber = request.PageNumber == 0 ? 1 : request.PageNumber;
            request.PageSize = request.PageSize == 0 ? 10 : request.PageSize;

            var filter = new CardItemFilterSpecification()
            {
                BoardId = request.BoardId,
                Title = request.CardTitle,
                IncludeIssueType = true,
                IssueTypes = request.IssueTypes,
                BoardLists = request.BoardLists,
                Sprints = request.Sprints,
                Statuses = new List<Domain.Enums.CardStatus> { Domain.Enums.CardStatus.Active },
            };

            filter.Build();

            var totalCards = await _cardRepository
                .Entities.Specify(filter)
                .CountAsync();

            string ordering;
            if (request.OrderBy == null || !request.OrderBy.Any() || request.OrderBy.FirstOrDefault() == null)
            {
                ordering = string.Join(",", new string[] { "dateCreated" });
            }
            else
            {
                ordering = string.Join(",", request.OrderBy);
            }

            var cards = await _cardRepository
                .Entities.AsNoTracking()
                .IgnoreQueryFilters()
                .Specify(filter)
                .OrderBy(ordering)
                .Skip((request.PageNumber - 1) * request.PageSize)
                    .Take(request.PageSize)
                .ToListAsync();

            var result = ManagementMapper.ToCardDtos(cards);

            return PaginatedResult<CardDto>
                .Success(result, totalCards, request.PageNumber, request.PageSize);
        }
    }
}
