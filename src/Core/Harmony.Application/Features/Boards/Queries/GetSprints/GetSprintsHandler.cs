using Harmony.Application.Mappings.Management;
using Harmony.Application.Contracts.Repositories;
using Harmony.Application.DTO;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Boards.Queries.GetSprints
{
    public class GetSprintsHandler : IRequestHandler<GetSprintsQuery, PaginatedResult<SprintDto>>
    {
        private readonly ISprintRepository _sprintRepository;

        public GetSprintsHandler(
            ISprintRepository sprintRepository)
        {
            _sprintRepository = sprintRepository;
        }

        public async ValueTask<PaginatedResult<SprintDto>> Handle(GetSprintsQuery request, CancellationToken cancellationToken)
        {
            request.PageNumber = request.PageNumber == 0 ? 1 : request.PageNumber;
            request.PageSize = request.PageSize == 0 ? 10 : request.PageSize;

            var totalSprints =
                await _sprintRepository.CountSprints(request.BoardId);

            var sprints = await _sprintRepository.SearchSprints(request.BoardId,
                 request.SearchTerm, request.PageNumber, request.PageSize, request.Statuses);

            var result = ManagementMapper.ToSprintDtos(sprints);

            return PaginatedResult<SprintDto>
                .Success(result, totalSprints, request.PageNumber, request.PageSize);
        }
    }
}
