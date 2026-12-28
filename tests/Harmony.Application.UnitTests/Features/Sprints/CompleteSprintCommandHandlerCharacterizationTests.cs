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
    /// Characterization tests (#57, roadmap R-05): they recorded what completing a sprint did before R-17. R-17 (#56)
    /// changed the five <c>_KnownIssue</c> tests to prove the new rules (NFR-607); the others keep their assertions, with
    /// the moves now going through <see cref="ICardService"/> under the board lock instead of the mediator.
    /// </summary>
    [Trait("Bug", "57")]
    public class CompleteSprintCommandHandlerCharacterizationTests
    {
        private const string UserId = "user-1";

        private static readonly DateTime NewStart = new(2027, 1, 4, 0, 0, 0, DateTimeKind.Utc);
        private static readonly DateTime NewEnd = new(2027, 1, 15, 0, 0, 0, DateTimeKind.Utc);

        private readonly Guid _boardId = Guid.NewGuid();
        private readonly Guid _sprintId = Guid.NewGuid();
        private readonly Sprint _sprint;
        private readonly List<Card> _pendingCards;

        private readonly ICurrentUserService _currentUserService = Substitute.For<ICurrentUserService>();
        private readonly ISprintRepository _sprintRepository = Substitute.For<ISprintRepository>();
        private readonly IBoardRepository _boardRepository = Substitute.For<IBoardRepository>();
        private readonly ICardRepository _cardRepository = Substitute.For<ICardRepository>();
        private readonly ICardService _cardService = Substitute.For<ICardService>();
        private readonly IBoardLock _boardLock = Substitute.For<IBoardLock>();
        private readonly ILockedTransaction _transaction = Substitute.For<ILockedTransaction>();
        private readonly TimeProvider _clock = Substitute.For<TimeProvider>();
        private readonly IStringLocalizer<CompleteSprintCommandHandler> _localizer =
            Substitute.For<IStringLocalizer<CompleteSprintCommandHandler>>();

        private readonly CompleteSprintCommandHandler _handler;

        public CompleteSprintCommandHandlerCharacterizationTests()
        {
            _localizer[Arg.Any<string>()].Returns(call => new LocalizedString(call.Arg<string>(), call.Arg<string>()));
            _currentUserService.UserId.Returns(UserId);
            _boardLock.BeginAsync(_boardId, Arg.Any<CancellationToken>()).Returns(_transaction);
            _clock.GetUtcNow().Returns(new DateTimeOffset(2027, 1, 15, 17, 30, 0, TimeSpan.Zero));

            _sprint = new Sprint { Id = _sprintId, BoardId = _boardId, Status = SprintStatus.Active };
            _sprintRepository.GetSprint(_sprintId).Returns(_sprint);
            _sprintRepository.Update(_sprint).Returns(1);

            _pendingCards = [new Card { Id = Guid.NewGuid() }, new Card { Id = Guid.NewGuid() }];
            _cardRepository.GetPendingSprintCards(_sprintId).Returns(_pendingCards);

            UseBoardLists(List(BoardListCardStatus.TODO), List(BoardListCardStatus.DONE));

            _cardService.MoveCardsToBacklog(Arg.Any<Guid>(), Arg.Any<List<Guid>>())
                .Returns(Result<List<Card>>.Success([]));
            _cardService.MoveCardsToSprint(Arg.Any<Guid>(), Arg.Any<List<Guid>>(), Arg.Any<Guid>(), Arg.Any<Guid>())
                .Returns(Result<List<Card>>.Success([]));

            _handler = new CompleteSprintCommandHandler(_currentUserService, _sprintRepository, _boardRepository,
                _cardRepository, _cardService, _boardLock, _clock, _localizer);
        }

        [Fact]
        public async Task Handle_NoCurrentUser_FailsAndLeavesTheSprintActive()
        {
            _currentUserService.UserId.Returns(string.Empty);

            var result = await _handler.Handle(Complete(c => c.MoveToBacklog = true),
                TestContext.Current.CancellationToken);

            result.Succeeded.ShouldBeFalse();
            _sprint.Status.ShouldBe(SprintStatus.Active);
        }

        [Fact]
        public async Task Handle_MoveToBacklog_MovesThePendingCardsAndCompletesTheSprint()
        {
            var result = await _handler.Handle(Complete(c => c.MoveToBacklog = true),
                TestContext.Current.CancellationToken);

            result.Succeeded.ShouldBeTrue();
            _sprint.Status.ShouldBe(SprintStatus.Completed);
            await _cardService.Received(1).MoveCardsToBacklog(_boardId,
                Arg.Is<List<Guid>>(ids => ids.SequenceEqual(_pendingCards.Select(card => card.Id))));
        }

        [Fact]
        public async Task Handle_MoveToExistingSprint_MovesThePendingCardsToItsTodoList()
        {
            var nextSprintId = UseDestination(SprintStatus.Idle);
            var todo = List(BoardListCardStatus.TODO);
            UseBoardLists(List(BoardListCardStatus.DONE), todo);

            var result = await _handler.Handle(Complete(c => c.MoveToSprintId = nextSprintId),
                TestContext.Current.CancellationToken);

            result.Succeeded.ShouldBeTrue();
            _sprint.Status.ShouldBe(SprintStatus.Completed);
            await _cardService.Received(1).MoveCardsToSprint(_boardId,
                Arg.Is<List<Guid>>(ids => ids.SequenceEqual(_pendingCards.Select(card => card.Id))), nextSprintId, todo.Id);
        }

        [Fact]
        [Trait("Requirement", "FR-609")]
        [Trait("Requirement", "NFR-607")]
        public async Task Handle_MoveToSprint_TakesTheTodoOrInProgressListWithLowestPosition()
        {
            var nextSprintId = UseDestination(SprintStatus.Idle);
            var inProgress = List(BoardListCardStatus.IN_PROGRESS, position: 1);
            var todo = List(BoardListCardStatus.TODO, position: 0);
            UseBoardLists(inProgress, todo);

            await _handler.Handle(Complete(c => c.MoveToSprintId = nextSprintId), TestContext.Current.CancellationToken);

            await _cardService.Received(1).MoveCardsToSprint(_boardId, Arg.Any<List<Guid>>(), nextSprintId, todo.Id);
        }

        [Fact]
        [Trait("Requirement", "FR-608")]
        [Trait("Requirement", "NFR-602")]
        public async Task Handle_MoveToSprintWithoutOpenList_FailsAndLeavesTheSprintActive()
        {
            var nextSprintId = UseDestination(SprintStatus.Idle);
            UseBoardLists(List(BoardListCardStatus.DONE));

            var result = await _handler.Handle(Complete(c => c.MoveToSprintId = nextSprintId),
                TestContext.Current.CancellationToken);

            result.Succeeded.ShouldBeFalse();
            result.Code.ShouldBe(ResultCode.Conflict);
            result.Messages.ShouldBe([SprintLifecycleMessages.NoOpenList]);
            _sprint.Status.ShouldBe(SprintStatus.Active);
            _cardService.ReceivedCalls().ShouldBeEmpty();
            await _transaction.DidNotReceive().CommitAsync();
        }

        [Fact]
        [Trait("Requirement", "FR-613")]
        public async Task Handle_MoveFails_FailsAndLeavesTheSprintActive()
        {
            _cardService.MoveCardsToBacklog(Arg.Any<Guid>(), Arg.Any<List<Guid>>())
                .Returns(Result<List<Card>>.Fail("move failed"));

            var result = await _handler.Handle(Complete(c => c.MoveToBacklog = true),
                TestContext.Current.CancellationToken);

            result.Succeeded.ShouldBeFalse();
            result.Messages.ShouldContain("move failed");
            _sprint.Status.ShouldBe(SprintStatus.Active);
            await _transaction.DidNotReceive().CommitAsync();
        }

        [Fact]
        public async Task Handle_CreateNewSprint_NamesItAfterTheBoardAndMovesThePendingCardsToIt()
        {
            _sprintRepository.CountSprints(_boardId).Returns(3);
            var created = CaptureCreatedSprint();

            var result = await _handler.Handle(CompleteToNewSprint(), TestContext.Current.CancellationToken);

            result.Succeeded.ShouldBeTrue();
            _sprint.Status.ShouldBe(SprintStatus.Completed);
            created.ShouldHaveSingleItem().BoardId.ShouldBe(_boardId);
            created[0].Name.ShouldBe("KEY - Sprint 4");
            await _cardService.Received(1).MoveCardsToSprint(_boardId, Arg.Any<List<Guid>>(), created[0].Id, Arg.Any<Guid>());
        }

        [Fact]
        [Trait("Requirement", "FR-606")]
        [Trait("Requirement", "FR-607")]
        [Trait("Requirement", "NFR-607")]
        public async Task Handle_CreateNewSprint_CreatesItWithTheRequestDates()
        {
            var created = CaptureCreatedSprint();

            await _handler.Handle(CompleteToNewSprint(), TestContext.Current.CancellationToken);

            var sprint = created.ShouldHaveSingleItem();
            sprint.StartDate.ShouldBe(NewStart);
            sprint.EndDate.ShouldBe(NewEnd);
            sprint.Status.ShouldBe(SprintStatus.Idle);
        }

        [Fact]
        [Trait("Requirement", "FR-613")]
        [Trait("Requirement", "NFR-607")]
        public async Task Handle_CreateNewSprintFails_FailsWithItsMessageAndCommitsNothing()
        {
            _sprintRepository.CreateAsync(Arg.Any<Sprint>()).Returns(0);

            var result = await _handler.Handle(CompleteToNewSprint(), TestContext.Current.CancellationToken);

            result.Succeeded.ShouldBeFalse();
            result.Messages.ShouldBe([SprintLifecycleMessages.NewSprintFailed]);
            _sprint.Status.ShouldBe(SprintStatus.Active);
            _cardService.ReceivedCalls().ShouldBeEmpty();
            await _transaction.DidNotReceive().CommitAsync();
        }

        [Fact]
        [Trait("Requirement", "FR-602")]
        [Trait("Requirement", "NFR-602")]
        [Trait("Requirement", "NFR-607")]
        public async Task Handle_NoDestinationWithUnfinishedIssues_RefusesWithConflict()
        {
            var result = await _handler.Handle(Complete(_ => { }), TestContext.Current.CancellationToken);

            result.Succeeded.ShouldBeFalse();
            result.Code.ShouldBe(ResultCode.Conflict);
            result.Messages.ShouldBe([SprintLifecycleMessages.ChooseDestination]);
            _sprint.Status.ShouldBe(SprintStatus.Active);
            _cardService.ReceivedCalls().ShouldBeEmpty();
            await _sprintRepository.DidNotReceive().Update(Arg.Any<Sprint>());
            await _transaction.DidNotReceive().CommitAsync();
        }

        [Fact]
        [Trait("Requirement", "FR-601")]
        [Trait("Requirement", "NFR-602")]
        [Trait("Requirement", "NFR-607")]
        public async Task Handle_IdleSprint_RefusesWithConflict()
        {
            _sprint.Status = SprintStatus.Idle;

            var result = await _handler.Handle(Complete(c => c.MoveToBacklog = true),
                TestContext.Current.CancellationToken);

            result.Succeeded.ShouldBeFalse();
            result.Code.ShouldBe(ResultCode.Conflict);
            result.Messages.ShouldBe([SprintLifecycleMessages.OnlyActiveCompletes]);
            _sprint.Status.ShouldBe(SprintStatus.Idle);
            _cardService.ReceivedCalls().ShouldBeEmpty();
            await _sprintRepository.DidNotReceive().Update(Arg.Any<Sprint>());
            await _transaction.DidNotReceive().CommitAsync();
        }

        [Fact]
        [Trait("Requirement", "FR-613")]
        public async Task Handle_SprintUpdateWritesNothing_Fails()
        {
            _sprintRepository.Update(_sprint).Returns(0);

            var result = await _handler.Handle(Complete(c => c.MoveToBacklog = true),
                TestContext.Current.CancellationToken);

            result.Succeeded.ShouldBeFalse();
            await _transaction.DidNotReceive().CommitAsync();
        }

        private CompleteSprintCommand Complete(Action<CompleteSprintCommand> options)
        {
            var command = new CompleteSprintCommand(_boardId, _sprintId);
            options(command);
            return command;
        }

        private CompleteSprintCommand CompleteToNewSprint() => Complete(c =>
        {
            c.CreateNewSprint = true;
            c.NewSprintStartDate = NewStart;
            c.NewSprintEndDate = NewEnd;
        });

        /// <summary>Records the sprints the handler creates, and gives each an ID as the database would.</summary>
        private List<Sprint> CaptureCreatedSprint()
        {
            var created = new List<Sprint>();
            _sprintRepository.CreateAsync(Arg.Any<Sprint>()).Returns(call =>
            {
                var sprint = call.Arg<Sprint>();
                sprint.Id = Guid.NewGuid();
                created.Add(sprint);
                return 1;
            });
            return created;
        }

        private Guid UseDestination(SprintStatus status)
        {
            var destination = new Sprint { Id = Guid.NewGuid(), BoardId = _boardId, Status = status };
            _sprintRepository.GetSprint(destination.Id).Returns(destination);
            return destination.Id;
        }

        private void UseBoardLists(params BoardList[] lists) =>
            _boardRepository.GetBoardWithLists(_boardId)
                .Returns(new Board { Id = _boardId, Key = "KEY", Lists = lists.ToList() });

        private BoardList List(BoardListCardStatus status, short position = 0) =>
            new() { Id = Guid.NewGuid(), BoardId = _boardId, CardStatus = status, Position = position };
    }
}
