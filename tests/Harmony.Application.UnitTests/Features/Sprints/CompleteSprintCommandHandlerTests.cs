using Harmony.Application.Authorization;
using Harmony.Application.Contracts.Persistence;
using Harmony.Application.Contracts.Repositories;
using Harmony.Application.Contracts.Services;
using Harmony.Application.Contracts.Services.Management;
using Harmony.Application.Features.Sprints;
using Harmony.Application.Features.Sprints.Commands.CompleteSprint;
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
    /// The completion rules of spec #56 at the handler: each refusal's result code and message, and that a refused
    /// request writes nothing and commits nothing (NFR-602).
    /// </summary>
    public class CompleteSprintCommandHandlerTests
    {
        private static readonly DateTime NewStart = new(2027, 1, 4, 0, 0, 0, DateTimeKind.Utc);
        private static readonly DateTime NewEnd = new(2027, 1, 15, 0, 0, 0, DateTimeKind.Utc);

        private readonly Guid _boardId = Guid.NewGuid();
        private readonly Sprint _sprint;
        private readonly List<Card> _pendingCards = [new Card { Id = Guid.NewGuid() }];

        private readonly ISprintRepository _sprintRepository = Substitute.For<ISprintRepository>();
        private readonly IBoardRepository _boardRepository = Substitute.For<IBoardRepository>();
        private readonly ICardRepository _cardRepository = Substitute.For<ICardRepository>();
        private readonly ICardService _cardService = Substitute.For<ICardService>();
        private readonly IBoardLock _boardLock = Substitute.For<IBoardLock>();
        private readonly ILockedTransaction _transaction = Substitute.For<ILockedTransaction>();
        private readonly TimeProvider _clock = Substitute.For<TimeProvider>();
        private readonly CompleteSprintCommandHandler _handler;

        private readonly IStringLocalizer<CompleteSprintCommandHandler> _localizer;

        public CompleteSprintCommandHandlerTests()
        {
            var currentUser = Substitute.For<ICurrentUserService>();
            currentUser.UserId.Returns("user-1");
            var localizer = Substitute.For<IStringLocalizer<CompleteSprintCommandHandler>>();
            localizer[Arg.Any<string>()].Returns(call => new LocalizedString(call.Arg<string>(), call.Arg<string>()));
            _localizer = localizer;
            _boardLock.BeginAsync(_boardId, Arg.Any<CancellationToken>()).Returns(_transaction);

            _sprint = new Sprint { Id = Guid.NewGuid(), BoardId = _boardId, Status = SprintStatus.Active };
            _sprintRepository.GetSprint(_sprint.Id).Returns(_sprint);
            _sprintRepository.Update(_sprint).Returns(1);
            _sprintRepository.CreateAsync(Arg.Any<Sprint>()).Returns(1);
            _cardRepository.GetPendingSprintCards(_sprint.Id).Returns(_pendingCards);
            _boardRepository.GetBoardWithLists(_boardId).Returns(new Board
            {
                Id = _boardId,
                Key = "KEY",
                Lists = [new BoardList { Id = Guid.NewGuid(), BoardId = _boardId, CardStatus = BoardListCardStatus.TODO }],
            });
            _cardService.MoveCardsToBacklog(Arg.Any<Guid>(), Arg.Any<List<Guid>>()).Returns(Result<List<Card>>.Success([]));
            _cardService.MoveCardsToSprint(Arg.Any<Guid>(), Arg.Any<List<Guid>>(), Arg.Any<Guid>(), Arg.Any<Guid>())
                .Returns(Result<List<Card>>.Success([]));

            _handler = new CompleteSprintCommandHandler(currentUser, _sprintRepository, _boardRepository, _cardRepository,
                _cardService, _boardLock, _clock, localizer);
        }

        [Fact]
        [Trait("Requirement", "NFR-608")]
        public async Task Handle_Refusal_ReturnsLocalizedMessage()
        {
            _sprint.Status = SprintStatus.Completed;
            _localizer[SprintLifecycleMessages.OnlyActiveCompletes]
                .Returns(new LocalizedString(SprintLifecycleMessages.OnlyActiveCompletes, "translated"));

            var result = await CompleteAsync(c => c.MoveToBacklog = true);

            result.Code.ShouldBe(ResultCode.Conflict);
            result.Messages.ShouldBe(["translated"]);
        }

        [Fact]
        [Trait("Requirement", "FR-601")]
        [Trait("Requirement", "NFR-602")]
        public async Task Handle_CompletedSprint_RefusesWithConflict()
        {
            _sprint.Status = SprintStatus.Completed;

            await ShouldRefuseAsync(await CompleteAsync(c => c.MoveToBacklog = true), SprintLifecycleMessages.OnlyActiveCompletes);
        }

        [Fact]
        [Trait("Requirement", "FR-605")]
        [Trait("Requirement", "NFR-602")]
        public async Task Handle_DestinationIsItself_RefusesWithConflict()
        {
            await ShouldRefuseAsync(await CompleteAsync(c => c.MoveToSprintId = _sprint.Id),
                SprintLifecycleMessages.ChooseOpenDestination);
        }

        [Fact]
        [Trait("Requirement", "FR-605")]
        [Trait("Requirement", "NFR-602")]
        public async Task Handle_DestinationCompleted_RefusesWithConflict()
        {
            var destination = Destination(SprintStatus.Completed);

            await ShouldRefuseAsync(await CompleteAsync(c => c.MoveToSprintId = destination.Id),
                SprintLifecycleMessages.ChooseOpenDestination);
        }

        [Fact]
        [Trait("Requirement", "FR-605")]
        [Trait("Requirement", "NFR-602")]
        public async Task Handle_DestinationGoneUnderLock_RefusesWithConflict()
        {
            var gone = Guid.NewGuid();
            _sprintRepository.GetSprint(gone).Returns((Sprint?)null);

            await ShouldRefuseAsync(await CompleteAsync(c => c.MoveToSprintId = gone),
                SprintLifecycleMessages.ChooseOpenDestination);
        }

        [Fact]
        [Trait("Requirement", "FR-606")]
        [Trait("Requirement", "NFR-602")]
        public async Task Handle_NewSprintWithoutEndDate_InputRefusal()
        {
            var result = await CompleteAsync(c =>
            {
                c.CreateNewSprint = true;
                c.NewSprintStartDate = NewStart;
            });

            await ShouldRefuseInputAsync(result, SprintLifecycleMessages.NewSprintNeedsDates);
        }

        [Fact]
        [Trait("Requirement", "FR-606")]
        [Trait("Requirement", "NFR-602")]
        public async Task Handle_NewSprintStartAfterEnd_InputRefusal()
        {
            var result = await CompleteAsync(c =>
            {
                c.CreateNewSprint = true;
                c.NewSprintStartDate = NewEnd;
                c.NewSprintEndDate = NewStart;
            });

            await ShouldRefuseInputAsync(result, SprintLifecycleMessages.NewSprintNeedsDates);
        }

        [Fact]
        [Trait("Requirement", "FR-606")]
        public async Task Handle_NewSprintEqualDates_Accepted()
        {
            var result = await CompleteAsync(c =>
            {
                c.CreateNewSprint = true;
                c.NewSprintStartDate = NewStart;
                c.NewSprintEndDate = NewStart;
            });

            result.Succeeded.ShouldBeTrue(string.Join("; ", result.Messages));
            await _sprintRepository.Received(1).CreateAsync(Arg.Is<Sprint>(sprint =>
                sprint.StartDate == NewStart && sprint.EndDate == NewStart));
            await _transaction.Received(1).CommitAsync();
        }

        [Fact]
        [Trait("Requirement", "FR-633")]
        [Trait("Requirement", "NFR-602")]
        public async Task Handle_TwoDestinations_InputRefusal()
        {
            var destination = Destination(SprintStatus.Idle);
            _cardRepository.GetPendingSprintCards(_sprint.Id).Returns([]);

            var result = await CompleteAsync(c =>
            {
                c.MoveToBacklog = true;
                c.MoveToSprintId = destination.Id;
            });

            await ShouldRefuseInputAsync(result, SprintLifecycleMessages.OneDestination);
        }

        [Fact]
        [Trait("Requirement", "FR-633")]
        public void Declare_MoveToSprintIdEmpty_DeclaresNoDestination()
        {
            var command = new CompleteSprintCommand(_boardId, _sprint.Id) { MoveToSprintId = Guid.Empty };
            var declaration = Substitute.For<IResourceDeclaration>();

            ((IResourceRequest)command).Declare(declaration);

            command.ExistingDestinationId().ShouldBeNull();
            declaration.Received(1).SameBoard(ResourceKind.Sprint, (Guid?)null);
        }

        [Fact]
        [Trait("Requirement", "FR-611")]
        public async Task Handle_NoUnfinishedIssuesNoDestination_CompletesWithoutMoving()
        {
            _cardRepository.GetPendingSprintCards(_sprint.Id).Returns([]);

            var result = await CompleteAsync(_ => { });

            result.Succeeded.ShouldBeTrue(string.Join("; ", result.Messages));
            _sprint.Status.ShouldBe(SprintStatus.Completed);
            _cardService.ReceivedCalls().ShouldBeEmpty();
            await _transaction.Received(1).CommitAsync();
        }

        [Fact]
        [Trait("Requirement", "FR-612")]
        public async Task Handle_Completes_StoresCompletedAndUtcTime()
        {
            _clock.GetUtcNow().Returns(new DateTimeOffset(2027, 1, 15, 19, 30, 0, TimeSpan.FromHours(2)));

            var result = await CompleteAsync(c => c.MoveToBacklog = true);

            result.Succeeded.ShouldBeTrue(string.Join("; ", result.Messages));
            _sprint.Status.ShouldBe(SprintStatus.Completed);
            _sprint.DateCompleted.ShouldBe(new DateTime(2027, 1, 15, 17, 30, 0, DateTimeKind.Utc));
            _sprint.DateCompleted!.Value.Kind.ShouldBe(DateTimeKind.Utc);
            await _sprintRepository.Received(1).Update(_sprint);
            await _transaction.Received(1).CommitAsync();
        }

        private Task<Result<bool>> CompleteAsync(Action<CompleteSprintCommand> options)
        {
            var command = new CompleteSprintCommand(_boardId, _sprint.Id);
            options(command);
            return _handler.Handle(command, TestContext.Current.CancellationToken).AsTask();
        }

        private Sprint Destination(SprintStatus status)
        {
            var destination = new Sprint { Id = Guid.NewGuid(), BoardId = _boardId, Status = status };
            _sprintRepository.GetSprint(destination.Id).Returns(destination);
            return destination;
        }

        /// <summary>A 409 under the lock: nothing written, nothing committed (NFR-602).</summary>
        private async Task ShouldRefuseAsync(Result<bool> result, string message)
        {
            result.Succeeded.ShouldBeFalse();
            result.Code.ShouldBe(ResultCode.Conflict);
            result.Messages.ShouldBe([message]);
            await ShouldHaveWrittenNothingAsync();
            await _transaction.DidNotReceive().CommitAsync();
        }

        /// <summary>An input refusal: no code, checked before the lock, nothing written.</summary>
        private async Task ShouldRefuseInputAsync(Result<bool> result, string message)
        {
            result.Succeeded.ShouldBeFalse();
            result.Code.ShouldBe(ResultCode.Ok);
            result.Messages.ShouldBe([message]);
            await ShouldHaveWrittenNothingAsync();
            await _boardLock.DidNotReceive().BeginAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        }

        private async Task ShouldHaveWrittenNothingAsync()
        {
            await _sprintRepository.DidNotReceive().Update(Arg.Any<Sprint>());
            await _sprintRepository.DidNotReceive().CreateAsync(Arg.Any<Sprint>());
            _cardService.ReceivedCalls().ShouldBeEmpty();
        }
    }
}
