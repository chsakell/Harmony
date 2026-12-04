using Harmony.Shared.Wrapper;
using Mediator;
using Harmony.Application.Contracts.Services;
using Harmony.Application.DTO;
using Harmony.Application.Mappings.Management;
using Harmony.Application.Contracts.Services.Management;

namespace Harmony.Application.Features.Cards.Commands.CreateSprintIssue
{
    public class CreateSprintIssueCommandHandler : IRequestHandler<CreateSprintIssueCommand, Result<CardDto>>
    {
        private readonly ICurrentUserService _currentUserService;
        private readonly ICardService _cardService;

        public CreateSprintIssueCommandHandler(ICurrentUserService currentUserService,
            ICardService cardService)
        {
            _currentUserService = currentUserService;
            _cardService = cardService;
        }
        public async ValueTask<Result<CardDto>> Handle(CreateSprintIssueCommand request, CancellationToken cancellationToken)
        {
            var userId = _currentUserService.UserId;

            if (string.IsNullOrEmpty(userId))
            {
                return await Result<CardDto>.FailAsync("Login required to complete this operator");
            }

            var operationResult = await _cardService
                .AddCardToSprint(
                boardId: request.BoardId,
                userId: userId,
                sprintId: request.SprintId,
                issueTypeId: request.IssueType.Id,
                boardListId: request.BoardListId,
                title: request.Title);

            if (operationResult.Succeeded)
            {
                var result = ManagementMapper.ToCardDto(operationResult.Data);

                return await Result<CardDto>.SuccessAsync(result, "Card added to sprint");
            }

            return await Result<CardDto>.FailAsync("Operation failed");
        }
    }
}
