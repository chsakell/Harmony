using Harmony.Application.Contracts.Persistence;
using Harmony.Application.Contracts.Repositories;
using Harmony.Application.Contracts.Services;
using Harmony.Application.DTO;
using Harmony.Application.Features.Boards.Commands.CreateSprint;
using Harmony.Application.Features.Sprints;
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
    /// The edit rules per sprint status (spec #56, FR-618 to FR-623, FR-634) at the handler level: each refusal has its
    /// result code and message, writes nothing and commits nothing (NFR-602).
    /// </summary>
    public class CreateEditSprintCommandHandlerTests
    {
        private const string InputRefusal = "Due date must be greater than start date";

        private readonly Guid _boardId = Guid.NewGuid();
        private readonly Guid _sprintId = Guid.NewGuid();
        private readonly ISprintRepository _sprintRepository = Substitute.For<ISprintRepository>();
        private readonly IBoardLock _boardLock = Substitute.For<IBoardLock>();
        private readonly ILockedTransaction _transaction = Substitute.For<ILockedTransaction>();
        private readonly CreateEditSprintCommandHandler _handler;

        private readonly IStringLocalizer<CreateEditSprintCommandHandler> _localizer;

        public CreateEditSprintCommandHandlerTests()
        {
            var currentUser = Substitute.For<ICurrentUserService>();
            currentUser.UserId.Returns("user-1");
            var localizer = Substitute.For<IStringLocalizer<CreateEditSprintCommandHandler>>();
            localizer[Arg.Any<string>()].Returns(call => new LocalizedString(call.Arg<string>(), call.Arg<string>()));
            _localizer = localizer;
            _boardLock.BeginAsync(_boardId, Arg.Any<CancellationToken>()).Returns(_transaction);
            _sprintRepository.Update(Arg.Any<Sprint>()).Returns(1);

            _handler = new CreateEditSprintCommandHandler(currentUser, _sprintRepository, _boardLock, localizer);
        }

        [Fact]
        [Trait("Requirement", "NFR-608")]
        public async Task Handle_Refusal_ReturnsLocalizedMessage()
        {
            Stored(SprintStatus.Completed, Dec(1), Dec(14));
            _localizer[SprintLifecycleMessages.CompletedKeepsDates]
                .Returns(new LocalizedString(SprintLifecycleMessages.CompletedKeepsDates, "translated"));

            var result = await EditAsync("Renamed", Dec(1), Dec(20));

            result.Code.ShouldBe(ResultCode.Conflict);
            result.Messages.ShouldBe(["translated"]);
        }

        [Fact]
        [Trait("Requirement", "FR-618")]
        [Trait("Requirement", "NFR-602")]
        public async Task Handle_CompletedSprintNewEndDate_RefusesWithConflict()
        {
            var sprint = Stored(SprintStatus.Completed, Dec(1), Dec(14));

            var result = await EditAsync("Renamed", Dec(1), Dec(20));

            await ShouldRefuseAsync(result, SprintLifecycleMessages.CompletedKeepsDates);
            sprint.ShouldSatisfyAllConditions(
                () => sprint.Name.ShouldBe("S1"),
                () => sprint.StartDate.ShouldBe(Dec(1)),
                () => sprint.EndDate.ShouldBe(Dec(14)));
        }

        [Fact]
        [Trait("Requirement", "FR-619")]
        public async Task Handle_CompletedSprintSameDatesNewName_StoresName()
        {
            var sprint = Stored(SprintStatus.Completed, Dec(1), Dec(14));

            // Same calendar dates, other times of day: the stored values are kept.
            var result = await EditAsync("Renamed", Dec(1).AddHours(9), Dec(14).AddHours(17));

            await ShouldStoreAsync(result, sprint);
            sprint.ShouldSatisfyAllConditions(
                () => sprint.Name.ShouldBe("Renamed"),
                () => sprint.StartDate.ShouldBe(Dec(1)),
                () => sprint.EndDate.ShouldBe(Dec(14)));
        }

        [Fact]
        [Trait("Requirement", "FR-619")]
        public async Task Handle_CompletedSprintWithoutDates_RenamesWithEmptyDates()
        {
            var sprint = Stored(SprintStatus.Completed, null, null);

            var result = await EditAsync("Renamed", null, null);

            await ShouldStoreAsync(result, sprint);
            sprint.Name.ShouldBe("Renamed");
        }

        [Fact]
        [Trait("Requirement", "FR-620")]
        [Trait("Requirement", "NFR-602")]
        public async Task Handle_ActiveSprintNewStartDate_RefusesWithConflict()
        {
            var sprint = Stored(SprintStatus.Active, Dec(1), Dec(14));

            var result = await EditAsync("S1", Dec(3), Dec(14));

            await ShouldRefuseAsync(result, SprintLifecycleMessages.RunningKeepsStart);
            sprint.StartDate.ShouldBe(Dec(1));
        }

        [Fact]
        [Trait("Requirement", "FR-621")]
        public async Task Handle_ActiveSprintWithoutStart_StoresGivenDates()
        {
            var sprint = Stored(SprintStatus.Active, null, null);

            var result = await EditAsync("S1", Dec(1), Dec(14));

            await ShouldStoreAsync(result, sprint);
            sprint.StartDate.ShouldBe(Dec(1));
            sprint.EndDate.ShouldBe(Dec(14));
        }

        [Fact]
        [Trait("Requirement", "FR-622")]
        [Trait("Requirement", "NFR-602")]
        public async Task Handle_ActiveSprintEmptiedEndDate_RefusesWithConflict()
        {
            var sprint = Stored(SprintStatus.Active, Dec(1), Dec(14));

            var result = await EditAsync("S1", Dec(1), null);

            await ShouldRefuseAsync(result, SprintLifecycleMessages.RunningKeepsDates);
            sprint.EndDate.ShouldBe(Dec(14));
        }

        [Fact]
        [Trait("Requirement", "FR-622")]
        public async Task Handle_LegacyActiveSprintWithoutDates_RenamesWithEmptyDates()
        {
            var sprint = Stored(SprintStatus.Active, null, null);

            var result = await EditAsync("Renamed", null, null);

            await ShouldStoreAsync(result, sprint);
            sprint.Name.ShouldBe("Renamed");
        }

        [Fact]
        [Trait("Requirement", "FR-623")]
        public async Task Handle_ActiveSprintLaterEndDate_Stores()
        {
            var sprint = Stored(SprintStatus.Active, Dec(1), Dec(14));

            var result = await EditAsync("S1", Dec(1), Dec(18));

            await ShouldStoreAsync(result, sprint);
            sprint.EndDate.ShouldBe(Dec(18));
        }

        [Fact]
        [Trait("Requirement", "FR-623")]
        [Trait("Requirement", "NFR-602")]
        public async Task Handle_ActiveSprintEndBeforeStart_InputRefusal()
        {
            var sprint = Stored(SprintStatus.Active, Dec(1), Dec(14));

            var result = await EditAsync("S1", Dec(1), new DateTime(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc));

            await ShouldRefuseInputAsync(result);
            sprint.EndDate.ShouldBe(Dec(14));
        }

        [Fact]
        [Trait("Requirement", "FR-623")]
        public async Task Handle_ActiveSprintEndEqualsStart_Stores()
        {
            var sprint = Stored(SprintStatus.Active, Dec(1), Dec(14));

            var result = await EditAsync("S1", Dec(1), Dec(1));

            await ShouldStoreAsync(result, sprint);
            sprint.EndDate.ShouldBe(Dec(1));
        }

        [Fact]
        [Trait("Requirement", "FR-634")]
        public async Task Handle_IdleSprintClearsDates_Stores()
        {
            var sprint = Stored(SprintStatus.Idle, Dec(1), Dec(14));

            var result = await EditAsync("S1", null, null);

            await ShouldStoreAsync(result, sprint);
            sprint.StartDate.ShouldBeNull();
            sprint.EndDate.ShouldBeNull();
        }

        [Fact]
        [Trait("Requirement", "FR-634")]
        [Trait("Requirement", "NFR-602")]
        public async Task Handle_IdleSprintStartAfterEnd_InputRefusal()
        {
            var sprint = Stored(SprintStatus.Idle, Dec(1), Dec(14));

            var result = await EditAsync("S1", Dec(14), Dec(1));

            await ShouldRefuseInputAsync(result);
            sprint.StartDate.ShouldBe(Dec(1));
        }

        [Fact]
        [Trait("Requirement", "FR-614")]
        [Trait("Requirement", "NFR-602")]
        public async Task Handle_SprintGoneUnderLock_RefusesWithConflict()
        {
            _sprintRepository.GetSprint(_sprintId).Returns((Sprint?)null);

            await ShouldRefuseAsync(await EditAsync("S1", Dec(1), Dec(14)), SprintLifecycleMessages.SprintGone);
        }

        private Sprint Stored(SprintStatus status, DateTime? start, DateTime? end)
        {
            var sprint = new Sprint { Id = _sprintId, BoardId = _boardId, Name = "S1", Status = status, StartDate = start, EndDate = end };
            _sprintRepository.GetSprint(_sprintId).Returns(sprint);
            return sprint;
        }

        private async Task<Result<SprintDto>> EditAsync(string name, DateTime? start, DateTime? end) =>
            await _handler.Handle(new CreateEditSprintCommand(_boardId)
            {
                SprintId = _sprintId,
                Name = name,
                Goal = "Goal",
                StartDate = start,
                EndDate = end,
            }, TestContext.Current.CancellationToken);

        private async Task ShouldStoreAsync(Result<SprintDto> result, Sprint sprint)
        {
            result.Succeeded.ShouldBeTrue(string.Join("; ", result.Messages));
            await _sprintRepository.Received(1).Update(sprint);
            await _transaction.Received(1).CommitAsync();

            // The sprint is read under the board lock (FR-614).
            Received.InOrder(() =>
            {
                _boardLock.BeginAsync(_boardId, Arg.Any<CancellationToken>());
                _sprintRepository.GetSprint(_sprintId);
            });
        }

        private async Task ShouldRefuseAsync(Result<SprintDto> result, string message)
        {
            result.Succeeded.ShouldBeFalse();
            result.Code.ShouldBe(ResultCode.Conflict);
            result.Messages.ShouldBe([message]);
            await _sprintRepository.DidNotReceive().Update(Arg.Any<Sprint>());
            await _transaction.DidNotReceive().CommitAsync();
        }

        private async Task ShouldRefuseInputAsync(Result<SprintDto> result)
        {
            result.Succeeded.ShouldBeFalse();
            result.Code.ShouldBe(ResultCode.Ok);
            result.Messages.ShouldBe([InputRefusal]);
            await _sprintRepository.DidNotReceive().Update(Arg.Any<Sprint>());
            await _transaction.DidNotReceive().CommitAsync();
        }

        private static DateTime Dec(int day) => new(2026, 12, day, 0, 0, 0, DateTimeKind.Utc);
    }
}
