using Harmony.Application.Contracts.Repositories;
using Harmony.Application.DTO.Automation;
using Harmony.Domain.Enums.Automations;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Automations.Queries.GetAutomations
{
    /// <summary>
    /// Handler for returning card labels
    /// </summary>
    public class GetAutomationsHandler : IRequestHandler<GetAutomationsQuery, IResult<IEnumerable<IAutomationDto>>>
    {
        private readonly IAutomationRepository _automationRepository;

        public GetAutomationsHandler(
            IAutomationRepository automationRepository)
        {
            _automationRepository = automationRepository;
        }

        public async ValueTask<IResult<IEnumerable<IAutomationDto>>> Handle(GetAutomationsQuery request, CancellationToken cancellationToken)
        {
            return
                request.AutomationType switch
                {
                    AutomationType.SyncParentAndChildIssues => await GetAutomations<SyncParentAndChildIssuesAutomationDto>(request),
                    AutomationType.SmartAutoAssign => await GetAutomations<SmartAutoAssignAutomationDto>(request),
                    AutomationType.SumUpStoryPoints => await GetAutomations<SumUpStoryPointsAutomationDto>(request),
                    _ => throw new NotImplementedException(),
                };
        }

        private async Task<IResult<IEnumerable<T>>> GetAutomations<T>(GetAutomationsQuery request)
        {
            var automations = await _automationRepository
                    .GetAutomations<T>(request.AutomationType, request.BoardId);
            return await Result<IEnumerable<T>>.SuccessAsync(automations);
        }
    }
}
