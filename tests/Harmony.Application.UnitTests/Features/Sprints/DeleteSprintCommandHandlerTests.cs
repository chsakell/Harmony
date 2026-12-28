using Harmony.Application.Contracts.Persistence;
using Harmony.Application.Contracts.Repositories;
using Harmony.Application.Contracts.Services;
using Harmony.Application.Contracts.Services.Management;
using Harmony.Application.Features.Sprints;
using Harmony.Application.Features.Sprints.Commands.DeleteSprint;
using Harmony.Domain.Entities;
using Harmony.Domain.Enums;
using Harmony.Shared.Wrapper;
using Microsoft.Extensions.Localization;
using NSubstitute;
using Shouldly;
using Xunit;

namespace Harmony.Application.UnitTests.Features.Sprints
{
    /// <summary>
    /// The delete rule (spec #56, FR-625) at the handler level: a sprint that is not Idle is refused with 409, and
    /// nothing is moved, deleted or committed (NFR-602).
    /// </summary>
    public class DeleteSprintCommandHandlerTests
    {
        private readonly Guid _boardId = Guid.NewGuid();
        private readonly Guid _sprintId = Guid.NewGuid();
        private readonly ISprintRepository _sprintRepository = Substitute.For<ISprintRepository>();
        private readonly ICardRepository _cardRepository = Substitute.For<ICardRepository>();
        private readonly ICardService _cardService = Substitute.For<ICardService>();
        private readonly IRetrospectiveRepository _retrospectiveRepository = Substitute.For<IRetrospectiveRepository>();
        private readonly IBoardLock _boardLock = Substitute.For<IBoardLock>();
        private readonly ILockedTransaction _transaction = Substitute.For<ILockedTransaction>();
        private readonly DeleteSprintCommandHandler _handler;

        private readonly IStringLocalizer<DeleteSprintCommandHandler> _localizer;

        public DeleteSprintCommandHandlerTests()
        {
            var currentUser = Substitute.For<ICurrentUserService>();
            currentUser.UserId.Returns("user-1");
            var localizer = Substitute.For<IStringLocalizer<DeleteSprintCommandHandler>>();
            localizer[Arg.Any<string>()].Returns(call => new LocalizedString(call.Arg<string>(), call.Arg<string>()));
            _localizer = localizer;
            _boardLock.BeginAsync(_boardId, Arg.Any<CancellationToken>()).Returns(_transaction);

            _handler = new DeleteSprintCommandHandler(currentUser, _sprintRepository, _cardRepository, _cardService,
                _retrospectiveRepository, _boardLock, localizer);
        }

        [Fact]
        [Trait("Requirement", "NFR-608")]
        public async Task Handle_Refusal_ReturnsLocalizedMessage()
        {
            Stored(SprintStatus.Active);
            _localizer[SprintLifecycleMessages.OnlyIdleDeletes]
                .Returns(new LocalizedString(SprintLifecycleMessages.OnlyIdleDeletes, "translated"));

            var result = await DeleteAsync();

            result.Code.ShouldBe(ResultCode.Conflict);
            result.Messages.ShouldBe(["translated"]);
        }

        [Fact]
        [Trait("Requirement", "FR-625")]
        [Trait("Requirement", "NFR-602")]
        public async Task Handle_ActiveSprint_RefusesWithConflict()
        {
            Stored(SprintStatus.Active);

            await ShouldRefuseAsync(await DeleteAsync(), SprintLifecycleMessages.OnlyIdleDeletes);
        }

        [Fact]
        [Trait("Requirement", "FR-625")]
        [Trait("Requirement", "NFR-602")]
        public async Task Handle_CompletedSprint_RefusesWithConflict()
        {
            Stored(SprintStatus.Completed);

            await ShouldRefuseAsync(await DeleteAsync(), SprintLifecycleMessages.OnlyIdleDeletes);
        }

        [Fact]
        [Trait("Requirement", "FR-614")]
        [Trait("Requirement", "NFR-602")]
        public async Task Handle_SprintGoneUnderLock_RefusesWithConflict()
        {
            await ShouldRefuseAsync(await DeleteAsync(), SprintLifecycleMessages.SprintGone);
        }

        private void Stored(SprintStatus status) =>
            _sprintRepository.GetSprint(_sprintId).Returns(new Sprint { Id = _sprintId, BoardId = _boardId, Status = status });

        private async Task<Result<bool>> DeleteAsync()
        {
            var result = await _handler.Handle(new DeleteSprintCommand(_boardId, _sprintId), TestContext.Current.CancellationToken);

            // The sprint is read under the board lock (FR-614).
            Received.InOrder(() =>
            {
                _boardLock.BeginAsync(_boardId, Arg.Any<CancellationToken>());
                _sprintRepository.GetSprint(_sprintId);
            });
            return result;
        }

        private async Task ShouldRefuseAsync(Result<bool> result, string message)
        {
            result.Succeeded.ShouldBeFalse();
            result.Code.ShouldBe(ResultCode.Conflict);
            result.Messages.ShouldBe([message]);
            await _cardService.DidNotReceive().MoveCardsToBacklog(Arg.Any<Guid>(), Arg.Any<List<Guid>>());
            await _cardRepository.DidNotReceive().UpdateRange(Arg.Any<List<Card>>());
            await _retrospectiveRepository.DidNotReceive().Update(Arg.Any<Retrospective>());
            await _sprintRepository.DidNotReceive().Delete(Arg.Any<Sprint>());
            await _transaction.DidNotReceive().CommitAsync();
        }
    }
}
