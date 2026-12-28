using Harmony.Application.Contracts.Persistence;
using Harmony.Application.Contracts.Repositories;
using Harmony.Application.Contracts.Services;
using Harmony.Application.Features.Sprints;
using Harmony.Application.Features.Sprints.Commands.StartSprint;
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
    /// The start rules (spec #56, FR-615 to FR-617) at the handler level: each refusal has its result code and message,
    /// writes nothing and commits nothing (NFR-602).
    /// </summary>
    public class StartSprintCommandHandlerTests
    {
        private readonly Guid _boardId = Guid.NewGuid();
        private readonly Guid _sprintId = Guid.NewGuid();
        private readonly ISprintRepository _sprintRepository = Substitute.For<ISprintRepository>();
        private readonly IBoardLock _boardLock = Substitute.For<IBoardLock>();
        private readonly ILockedTransaction _transaction = Substitute.For<ILockedTransaction>();
        private readonly StartSprintCommandHandler _handler;

        private readonly IStringLocalizer<StartSprintCommandHandler> _localizer;

        public StartSprintCommandHandlerTests()
        {
            var currentUser = Substitute.For<ICurrentUserService>();
            currentUser.UserId.Returns("user-1");
            var localizer = Substitute.For<IStringLocalizer<StartSprintCommandHandler>>();
            localizer[Arg.Any<string>()].Returns(call => new LocalizedString(call.Arg<string>(), call.Arg<string>()));
            _localizer = localizer;
            _boardLock.BeginAsync(_boardId, Arg.Any<CancellationToken>()).Returns(_transaction);
            _sprintRepository.Update(Arg.Any<Sprint>()).Returns(1);

            _handler = new StartSprintCommandHandler(currentUser, _sprintRepository, _boardLock, localizer);
        }

        [Fact]
        [Trait("Requirement", "NFR-608")]
        public async Task Handle_Refusal_ReturnsLocalizedMessage()
        {
            Stored(SprintStatus.Active, Day(1), Day(14));
            _localizer[SprintLifecycleMessages.OnlyIdleStarts]
                .Returns(new LocalizedString(SprintLifecycleMessages.OnlyIdleStarts, "translated"));

            var result = await StartAsync();

            result.Code.ShouldBe(ResultCode.Conflict);
            result.Messages.ShouldBe(["translated"]);
        }

        [Fact]
        [Trait("Requirement", "FR-615")]
        [Trait("Requirement", "NFR-602")]
        public async Task Handle_ActiveSprint_RefusesWithConflict()
        {
            var sprint = Stored(SprintStatus.Active, Day(1), Day(14));

            await ShouldRefuseAsync(await StartAsync(), SprintLifecycleMessages.OnlyIdleStarts);
            sprint.Status.ShouldBe(SprintStatus.Active);
        }

        [Fact]
        [Trait("Requirement", "FR-615")]
        [Trait("Requirement", "NFR-602")]
        public async Task Handle_CompletedSprint_RefusesWithConflict()
        {
            var sprint = Stored(SprintStatus.Completed, Day(1), Day(14));

            await ShouldRefuseAsync(await StartAsync(), SprintLifecycleMessages.OnlyIdleStarts);
            sprint.Status.ShouldBe(SprintStatus.Completed);
        }

        [Fact]
        [Trait("Requirement", "FR-616")]
        [Trait("Requirement", "NFR-602")]
        public async Task Handle_IdleSprintWithoutEndDate_RefusesWithConflict()
        {
            var sprint = Stored(SprintStatus.Idle, Day(1), null);

            await ShouldRefuseAsync(await StartAsync(), SprintLifecycleMessages.StartNeedsDates);
            sprint.Status.ShouldBe(SprintStatus.Idle);
        }

        [Fact]
        [Trait("Requirement", "FR-616")]
        [Trait("Requirement", "NFR-602")]
        public async Task Handle_IdleSprintWithoutStartDate_RefusesWithConflict()
        {
            var sprint = Stored(SprintStatus.Idle, null, Day(14));

            await ShouldRefuseAsync(await StartAsync(), SprintLifecycleMessages.StartNeedsDates);
            sprint.Status.ShouldBe(SprintStatus.Idle);
        }

        [Fact]
        [Trait("Requirement", "FR-617")]
        public async Task Handle_IdleSprintWithDates_StartsAndCommits()
        {
            var sprint = Stored(SprintStatus.Idle, Day(1), Day(14));

            var result = await StartAsync();

            result.Succeeded.ShouldBeTrue();
            sprint.Status.ShouldBe(SprintStatus.Active);
            await _sprintRepository.Received(1).Update(sprint);
            await _transaction.Received(1).CommitAsync();
        }

        [Fact]
        [Trait("Requirement", "FR-617")]
        public async Task Handle_BoardHasAnotherActiveSprint_StillStarts()
        {
            _sprintRepository.GetActiveSprints(_boardId).Returns([new Sprint { Id = Guid.NewGuid(), BoardId = _boardId, Status = SprintStatus.Active }]);
            var sprint = Stored(SprintStatus.Idle, Day(1), Day(14));

            var result = await StartAsync();

            result.Succeeded.ShouldBeTrue();
            sprint.Status.ShouldBe(SprintStatus.Active);
        }

        [Fact]
        [Trait("Requirement", "FR-614")]
        [Trait("Requirement", "NFR-602")]
        public async Task Handle_SprintGoneUnderLock_RefusesWithConflict()
        {
            _sprintRepository.GetSprint(_sprintId).Returns((Sprint?)null);

            await ShouldRefuseAsync(await StartAsync(), SprintLifecycleMessages.SprintGone);
        }

        private Sprint Stored(SprintStatus status, DateTime? start, DateTime? end)
        {
            var sprint = new Sprint { Id = _sprintId, BoardId = _boardId, Name = "S1", Status = status, StartDate = start, EndDate = end };
            _sprintRepository.GetSprint(_sprintId).Returns(sprint);
            return sprint;
        }

        private async Task<Result<bool>> StartAsync()
        {
            var result = await _handler.Handle(new StartSprintCommand(_boardId, _sprintId), TestContext.Current.CancellationToken);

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
            await _sprintRepository.DidNotReceive().Update(Arg.Any<Sprint>());
            await _transaction.DidNotReceive().CommitAsync();
        }

        private static DateTime Day(int day) => new(2027, 1, day, 0, 0, 0, DateTimeKind.Utc);
    }
}
