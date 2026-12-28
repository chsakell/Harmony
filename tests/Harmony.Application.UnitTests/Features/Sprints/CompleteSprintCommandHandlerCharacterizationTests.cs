using Harmony.Application.Contracts.Repositories;
using Harmony.Application.Contracts.Services;
using Harmony.Application.DTO;
using Harmony.Application.Features.Boards.Commands.CreateSprint;
using Harmony.Application.Features.Cards.Commands.MoveToBacklog;
using Harmony.Application.Features.Cards.Commands.MoveToSprint;
using Harmony.Application.Features.Sprints.Commands.CompleteSprint;
using Harmony.Domain.Entities;
using Harmony.Domain.Enums;
using Harmony.Shared.Wrapper;
using Mediator;
using Microsoft.Extensions.Localization;
using NSubstitute;
using Shouldly;
using Xunit;

namespace Harmony.Application.UnitTests.Features.Sprints
{
    /// <summary>
    /// Characterization tests (#57, roadmap R-05): they record what completing a sprint does today, so R-17 changes it
    /// on purpose. A test whose name ends in <c>_KnownIssue</c> pins a defect listed in <c>docs/roadmap.md</c>.
    /// </summary>
    [Trait("Bug", "57")]
    public class CompleteSprintCommandHandlerCharacterizationTests
    {
        private const string UserId = "user-1";

        private readonly Guid _boardId = Guid.NewGuid();
        private readonly Guid _sprintId = Guid.NewGuid();
        private readonly Sprint _sprint;
        private readonly List<Card> _pendingCards;
        private readonly List<IBaseRequest> _sent = [];

        private readonly ICurrentUserService _currentUserService = Substitute.For<ICurrentUserService>();
        private readonly ISprintRepository _sprintRepository = Substitute.For<ISprintRepository>();
        private readonly IMediator _mediator = Substitute.For<IMediator>();
        private readonly IBoardRepository _boardRepository = Substitute.For<IBoardRepository>();
        private readonly ICardRepository _cardRepository = Substitute.For<ICardRepository>();
        private readonly IStringLocalizer<CompleteSprintCommandHandler> _localizer =
            Substitute.For<IStringLocalizer<CompleteSprintCommandHandler>>();

        private readonly CompleteSprintCommandHandler _handler;

        public CompleteSprintCommandHandlerCharacterizationTests()
        {
            _localizer[Arg.Any<string>()].Returns(call => new LocalizedString(call.Arg<string>(), call.Arg<string>()));
            _currentUserService.UserId.Returns(UserId);

            _sprint = new Sprint { Id = _sprintId, BoardId = _boardId, Status = SprintStatus.Active };
            _sprintRepository.GetSprint(_sprintId).Returns(_sprint);
            _sprintRepository.Update(_sprint).Returns(1);

            _pendingCards = [new Card { Id = Guid.NewGuid() }, new Card { Id = Guid.NewGuid() }];
            _cardRepository.GetPendingSprintCards(_sprintId).Returns(_pendingCards);

            UseBoardLists(List(BoardListCardStatus.TODO), List(BoardListCardStatus.DONE));

            // MoveToBacklog and MoveToSprint share a response type.
            _mediator.Send(Arg.Any<IRequest<IResult<List<CardDto>>>>(), Arg.Any<CancellationToken>())
                .Returns(call =>
                {
                    _sent.Add(call.Arg<IRequest<IResult<List<CardDto>>>>());
                    return new ValueTask<IResult<List<CardDto>>>(Result<List<CardDto>>.Success([]));
                });

            _handler = new CompleteSprintCommandHandler(_currentUserService, _sprintRepository, _mediator,
                _boardRepository, _cardRepository, _localizer);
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
            var move = _sent.ShouldHaveSingleItem().ShouldBeOfType<MoveToBacklogCommand>();
            move.BoardId.ShouldBe(_boardId);
            move.Cards.ShouldBe(_pendingCards.Select(card => card.Id));
        }

        [Fact]
        public async Task Handle_MoveToExistingSprint_MovesThePendingCardsToItsTodoList()
        {
            var nextSprintId = Guid.NewGuid();
            var todo = List(BoardListCardStatus.TODO);
            UseBoardLists(List(BoardListCardStatus.DONE), todo);

            var result = await _handler.Handle(Complete(c => c.MoveToSprintId = nextSprintId),
                TestContext.Current.CancellationToken);

            result.Succeeded.ShouldBeTrue();
            _sprint.Status.ShouldBe(SprintStatus.Completed);
            var move = _sent.ShouldHaveSingleItem().ShouldBeOfType<MoveToSprintCommand>();
            move.SprintId.ShouldBe(nextSprintId);
            move.BoardListId.ShouldBe(todo.Id);
            move.Cards.ShouldBe(_pendingCards.Select(card => card.Id));
        }

        [Fact]
        public async Task Handle_MoveToSprint_TakesTheFirstOpenListInLoadOrder_KnownIssue()
        {
            // R-17: the target list is the first To Do or In Progress list as loaded, not the board's first column.
            var inProgress = List(BoardListCardStatus.IN_PROGRESS, position: 1);
            var todo = List(BoardListCardStatus.TODO, position: 0);
            UseBoardLists(inProgress, todo);

            await _handler.Handle(Complete(c => c.MoveToSprintId = Guid.NewGuid()),
                TestContext.Current.CancellationToken);

            _sent.ShouldHaveSingleItem().ShouldBeOfType<MoveToSprintCommand>().BoardListId.ShouldBe(inProgress.Id);
        }

        [Fact]
        public async Task Handle_MoveToSprintWithoutOpenList_FailsAndLeavesTheSprintActive()
        {
            UseBoardLists(List(BoardListCardStatus.DONE));

            var result = await _handler.Handle(Complete(c => c.MoveToSprintId = Guid.NewGuid()),
                TestContext.Current.CancellationToken);

            result.Succeeded.ShouldBeFalse();
            _sprint.Status.ShouldBe(SprintStatus.Active);
            _sent.ShouldBeEmpty();
        }

        [Fact]
        public async Task Handle_MoveFails_FailsAndLeavesTheSprintActive()
        {
            _mediator.Send(Arg.Any<IRequest<IResult<List<CardDto>>>>(), Arg.Any<CancellationToken>())
                .Returns(new ValueTask<IResult<List<CardDto>>>(Result<List<CardDto>>.Fail("move failed")));

            var result = await _handler.Handle(Complete(c => c.MoveToBacklog = true),
                TestContext.Current.CancellationToken);

            result.Succeeded.ShouldBeFalse();
            result.Messages.ShouldContain("move failed");
            _sprint.Status.ShouldBe(SprintStatus.Active);
        }

        [Fact]
        public async Task Handle_CreateNewSprint_NamesItAfterTheBoardAndMovesThePendingCardsToIt()
        {
            var newSprintId = Guid.NewGuid();
            _sprintRepository.CountSprints(_boardId).Returns(3);
            CreateEditSprintCommand? created = null;
            _mediator.Send(Arg.Any<IRequest<Result<SprintDto>>>(), Arg.Any<CancellationToken>())
                .Returns(call =>
                {
                    created = call.Arg<IRequest<Result<SprintDto>>>() as CreateEditSprintCommand;
                    return new ValueTask<Result<SprintDto>>(Result<SprintDto>.Success(new SprintDto { Id = newSprintId }));
                });

            var result = await _handler.Handle(Complete(c => c.CreateNewSprint = true),
                TestContext.Current.CancellationToken);

            result.Succeeded.ShouldBeTrue();
            _sprint.Status.ShouldBe(SprintStatus.Completed);
            created.ShouldNotBeNull();
            created.BoardId.ShouldBe(_boardId);
            created.Name.ShouldBe("KEY - Sprint 4");
            _sent.ShouldHaveSingleItem().ShouldBeOfType<MoveToSprintCommand>().SprintId.ShouldBe(newSprintId);
        }

        [Fact]
        public async Task Handle_CreateNewSprint_CreatesItWithoutDates_KnownIssue()
        {
            // R-17: a new sprint must have start and end dates.
            CreateEditSprintCommand? created = null;
            _mediator.Send(Arg.Any<IRequest<Result<SprintDto>>>(), Arg.Any<CancellationToken>())
                .Returns(call =>
                {
                    created = call.Arg<IRequest<Result<SprintDto>>>() as CreateEditSprintCommand;
                    return new ValueTask<Result<SprintDto>>(Result<SprintDto>.Success(new SprintDto { Id = Guid.NewGuid() }));
                });

            await _handler.Handle(Complete(c => c.CreateNewSprint = true), TestContext.Current.CancellationToken);

            created.ShouldNotBeNull();
            created.StartDate.ShouldBeNull();
            created.EndDate.ShouldBeNull();
        }

        [Fact]
        public async Task Handle_CreateNewSprintFails_ThrowsNullReferenceException_KnownIssue()
        {
            // R-17: a failed "create next sprint" step should fail the request, not crash it.
            _mediator.Send(Arg.Any<IRequest<Result<SprintDto>>>(), Arg.Any<CancellationToken>())
                .Returns(new ValueTask<Result<SprintDto>>(Result<SprintDto>.Fail("create failed")));

            await Should.ThrowAsync<NullReferenceException>(async () =>
                await _handler.Handle(Complete(c => c.CreateNewSprint = true), TestContext.Current.CancellationToken));

            _sprint.Status.ShouldBe(SprintStatus.Active);
        }

        [Fact]
        public async Task Handle_NoOptionChosen_CompletesTheSprintWithItsPendingCardsInside_KnownIssue()
        {
            // R-17: every unfinished issue should leave the completed sprint.
            var result = await _handler.Handle(Complete(_ => { }), TestContext.Current.CancellationToken);

            result.Succeeded.ShouldBeTrue();
            _sprint.Status.ShouldBe(SprintStatus.Completed);
            _sent.ShouldBeEmpty();
            await _cardRepository.DidNotReceive().GetPendingSprintCards(Arg.Any<Guid>());
        }

        [Fact]
        public async Task Handle_IdleSprint_CompletesIt_KnownIssue()
        {
            // R-17: only Active sprints can be completed.
            _sprint.Status = SprintStatus.Idle;

            var result = await _handler.Handle(Complete(c => c.MoveToBacklog = true),
                TestContext.Current.CancellationToken);

            result.Succeeded.ShouldBeTrue();
            _sprint.Status.ShouldBe(SprintStatus.Completed);
        }

        [Fact]
        public async Task Handle_SprintUpdateWritesNothing_Fails()
        {
            _sprintRepository.Update(_sprint).Returns(0);

            var result = await _handler.Handle(Complete(c => c.MoveToBacklog = true),
                TestContext.Current.CancellationToken);

            result.Succeeded.ShouldBeFalse();
        }

        private CompleteSprintCommand Complete(Action<CompleteSprintCommand> options)
        {
            var command = new CompleteSprintCommand(_boardId, _sprintId);
            options(command);
            return command;
        }

        private void UseBoardLists(params BoardList[] lists) =>
            _boardRepository.GetBoardWithLists(_boardId)
                .Returns(new Board { Id = _boardId, Key = "KEY", Lists = lists.ToList() });

        private BoardList List(BoardListCardStatus status, short position = 0) =>
            new() { Id = Guid.NewGuid(), BoardId = _boardId, CardStatus = status, Position = position };
    }
}
