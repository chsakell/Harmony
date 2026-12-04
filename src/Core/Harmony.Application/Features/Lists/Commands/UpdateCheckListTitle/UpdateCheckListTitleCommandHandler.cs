using Harmony.Application.Contracts.Repositories;
using Harmony.Shared.Wrapper;
using Mediator;
using Microsoft.Extensions.Localization;
using Harmony.Application.Contracts.Services;

namespace Harmony.Application.Features.Lists.Commands.UpdateCheckListTitle
{
    public class UpdateCheckListTitleCommandHandler : IRequestHandler<UpdateCheckListTitleCommand, Result<bool>>
    {
        private readonly ICheckListRepository _checkListRepository;
        private readonly ICurrentUserService _currentUserService;
        private readonly IStringLocalizer<UpdateCheckListTitleCommandHandler> _localizer;

        public UpdateCheckListTitleCommandHandler(ICheckListRepository checkListRepository,
            ICurrentUserService currentUserService,
            IStringLocalizer<UpdateCheckListTitleCommandHandler> localizer)
        {
            _checkListRepository = checkListRepository;
            _currentUserService = currentUserService;
            _localizer = localizer;
        }
        public async ValueTask<Result<bool>> Handle(UpdateCheckListTitleCommand request, CancellationToken cancellationToken)
        {
            var userId = _currentUserService.UserId;

            if (string.IsNullOrEmpty(userId))
            {
                return await Result<bool>.FailAsync(_localizer["Login required to complete this operator"]);
            }

            var list = await _checkListRepository.Get(request.ListId);

            list.Title = request.Title;

            var dbResult = await _checkListRepository.Update(list);

            if (dbResult > 0)
            {
                return await Result<bool>.SuccessAsync(true, _localizer["List title updated"]);
            }

            return await Result<bool>.FailAsync(_localizer["Operation failed"]);
        }
    }
}
