using Harmony.Application.Constants;
using Harmony.Application.Contracts.Messaging;
using Harmony.Application.Contracts.Repositories;
using Harmony.Application.Contracts.Services;
using Harmony.Application.Contracts.Services.Management;
using Harmony.Application.Features.Cards.Commands.MoveCard;
using Harmony.Application.Models;
using Harmony.Application.Notifications;
using Harmony.Application.Notifications.Email;
using Harmony.Domain.Entities;
using Harmony.Domain.Enums;
using Microsoft.Extensions.Localization;
using NSubstitute;
using Shouldly;
using Xunit;

namespace Harmony.Application.UnitTests.Features.Cards
{
    /// <summary>
    /// Characterization tests (#57, roadmap R-05): they record what moving a card does today, so the Scrum fixes
    /// (R-18, R-20) change it on purpose. A test whose name ends in <c>_KnownIssue</c> pins a defect listed in
    /// <c>docs/roadmap.md</c>; the item that fixes it changes the test.
    /// </summary>
    [Trait("Bug", "57")]
    public class MoveCardCommandHandlerCharacterizationTests
    {
        private const string UserId = "user-1";

        private readonly Guid _boardId = Guid.NewGuid();
        private readonly BoardList _todo;
        private readonly BoardList _inProgress;
        private readonly BoardList _done;
        private readonly Dictionary<Guid, BoardList> _lists;

        private readonly ICardService _cardService = Substitute.For<ICardService>();
        private readonly ICardRepository _cardRepository = Substitute.For<ICardRepository>();
        private readonly INotificationsPublisher _notificationsPublisher = Substitute.For<INotificationsPublisher>();
        private readonly ICurrentUserService _currentUserService = Substitute.For<ICurrentUserService>();
        private readonly IBoardService _boardService = Substitute.For<IBoardService>();
        private readonly IStringLocalizer<MoveCardCommandHandler> _localizer =
            Substitute.For<IStringLocalizer<MoveCardCommandHandler>>();

        private readonly MoveCardCommandHandler _handler;

        public MoveCardCommandHandlerCharacterizationTests()
        {
            _todo = List(BoardListCardStatus.TODO);
            _inProgress = List(BoardListCardStatus.IN_PROGRESS);
            _done = List(BoardListCardStatus.DONE);
            _lists = new[] { _todo, _inProgress, _done }.ToDictionary(list => list.Id);

            _localizer[Arg.Any<string>()].Returns(call => new LocalizedString(call.Arg<string>(), call.Arg<string>()));
            _currentUserService.UserId.Returns(UserId);
            _cardRepository.Update(Arg.Any<Card>()).Returns(1);

            // Like CardService.PositionCard: a move with a list puts the card in that list.
            _cardService.PositionCard(Arg.Any<Card>(), Arg.Any<Guid?>(), Arg.Any<short>(), Arg.Any<CardStatus>())
                .Returns(call =>
                {
                    var card = call.Arg<Card>();
                    card.BoardListId = call.ArgAt<Guid?>(1) ?? card.BoardListId;
                    return true;
                });

            // Like the repository: load the card's current list.
            _cardRepository.LoadBoardListEntryAsync(Arg.Any<Card>()).Returns(call =>
            {
                var card = call.Arg<Card>();
                card.BoardList = card.BoardListId.HasValue ? _lists[card.BoardListId.Value] : null!;
                return Task.CompletedTask;
            });

            _boardService.GetBoardInfo(_boardId)
                .Returns(new BoardInfo { Id = _boardId, IndexName = "board-index" });

            _handler = new MoveCardCommandHandler(_cardService, _cardRepository, _notificationsPublisher,
                _currentUserService, _boardService, _localizer);
        }

        [Fact]
        public async Task Handle_NoCurrentUser_FailsWithoutMoving()
        {
            _currentUserService.UserId.Returns(string.Empty);

            var result = await _handler.Handle(Move(Guid.NewGuid(), _todo.Id, 0), TestContext.Current.CancellationToken);

            result.Succeeded.ShouldBeFalse();
            await _cardService.DidNotReceiveWithAnyArgs().PositionCard(default!, default, default, default);
        }

        [Fact]
        public async Task Handle_WithoutPosition_PutsTheCardLastInTheList()
        {
            var card = CardIn(_todo);
            _cardRepository.CountCards(_inProgress.Id).Returns(4);

            var result = await _handler.Handle(Move(card.Id, _inProgress.Id, position: null),
                TestContext.Current.CancellationToken);

            result.Succeeded.ShouldBeTrue();
            await _cardService.Received(1).PositionCard(card, _inProgress.Id, 4, CardStatus.Active);
        }

        [Fact]
        public async Task Handle_PositionCardFails_FailsWithoutNotifications()
        {
            var card = CardIn(_todo);
            _cardService.PositionCard(Arg.Any<Card>(), Arg.Any<Guid?>(), Arg.Any<short>(), Arg.Any<CardStatus>())
                .Returns(false);

            var result = await _handler.Handle(Move(card.Id, _inProgress.Id, 0), TestContext.Current.CancellationToken);

            result.Succeeded.ShouldBeFalse();
            _notificationsPublisher.ReceivedCalls().ShouldBeEmpty();
        }

        [Fact]
        public async Task Handle_IntoDoneList_SetsDateCompletedAndSendsTheCompletedEmail()
        {
            var card = CardIn(_inProgress);

            var result = await _handler.Handle(Move(card.Id, _done.Id, 0), TestContext.Current.CancellationToken);

            result.Succeeded.ShouldBeTrue();
            card.DateCompleted.ShouldNotBeNull();
            await _notificationsPublisher.Received(1).PublishEmailNotificationAsync(
                Arg.Is<CardCompletedNotification>(notification => notification.Id == card.Id));
        }

        [Fact]
        public async Task Handle_IntoDoneList_DateCompletedIsServerLocalTime_KnownIssue()
        {
            // R-18: DateCompleted should be UTC.
            var card = CardIn(_inProgress);

            await _handler.Handle(Move(card.Id, _done.Id, 0), TestContext.Current.CancellationToken);

            card.DateCompleted!.Value.Kind.ShouldBe(DateTimeKind.Local);
        }

        [Fact]
        public async Task Handle_ReorderInsideDone_ResetsDateCompletedAndResendsTheEmail_KnownIssue()
        {
            // R-18: the date and the email belong to entering Done, not to every reorder inside it.
            var completedLastWeek = DateTime.Now.AddDays(-7);
            var card = CardIn(_done);
            card.DateCompleted = completedLastWeek;

            await _handler.Handle(Move(card.Id, _done.Id, 1), TestContext.Current.CancellationToken);

            card.DateCompleted.ShouldNotBe(completedLastWeek);
            card.DateCompleted!.Value.ShouldBeGreaterThan(completedLastWeek);
            await _notificationsPublisher.Received(1)
                .PublishEmailNotificationAsync(Arg.Any<CardCompletedNotification>());
        }

        [Fact]
        public async Task Handle_OutOfDoneList_ClearsDateCompleted()
        {
            var card = CardIn(_done);
            card.DateCompleted = DateTime.Now.AddDays(-1);

            await _handler.Handle(Move(card.Id, _inProgress.Id, 0), TestContext.Current.CancellationToken);

            card.DateCompleted.ShouldBeNull();
            await _notificationsPublisher.DidNotReceiveWithAnyArgs()
                .PublishEmailNotificationAsync<CardCompletedNotification>(default!);
        }

        [Fact]
        public async Task Handle_ToAnotherList_PublishesCardMovedToNotifications()
        {
            var card = CardIn(_todo);
            var command = Move(card.Id, _done.Id, 2);

            await _handler.Handle(command, TestContext.Current.CancellationToken);

            await _notificationsPublisher.Received(1).PublishMessageAsync(
                Arg.Is<CardMovedMessage>(message =>
                    message.CardId == card.Id
                    && message.MovedFromListId == _todo.Id
                    && message.MovedToListId == _done.Id
                    && message.ToPosition == 2
                    && message.IsCompleted
                    && message.UpdateId == command.UpdateId),
                NotificationType.CardMoved,
                BrokerConstants.RoutingKeys.Notifications);
        }

        [Fact]
        public async Task Handle_ChildIssueWithoutPosition_ChangesListOnlyAndPublishesToAutomations()
        {
            var card = CardIn(_todo);
            card.ParentCardId = Guid.NewGuid();

            var result = await _handler.Handle(Move(card.Id, _inProgress.Id, position: null),
                TestContext.Current.CancellationToken);

            result.Succeeded.ShouldBeTrue();
            card.BoardListId.ShouldBe(_inProgress.Id);
            await _cardService.DidNotReceiveWithAnyArgs().PositionCard(default!, default, default, default);
            await _notificationsPublisher.Received(1).PublishMessageAsync(
                Arg.Is<CardMovedMessage>(message =>
                    message.CardId == card.Id
                    && message.ParentCardId == card.ParentCardId
                    && message.MovedToListId == _inProgress.Id
                    && message.ToPosition == null),
                NotificationType.CardMoved,
                BrokerConstants.RoutingKeys.Automation);
        }

        [Fact]
        public async Task Handle_ChildIssueWithoutPositionIntoDone_SetsNoDateCompleted_KnownIssue()
        {
            // R-18: every move into Done should set DateCompleted; this path skips it and the email.
            var card = CardIn(_inProgress);
            card.ParentCardId = Guid.NewGuid();

            await _handler.Handle(Move(card.Id, _done.Id, position: null), TestContext.Current.CancellationToken);

            card.BoardListId.ShouldBe(_done.Id);
            card.DateCompleted.ShouldBeNull();
            await _notificationsPublisher.DidNotReceiveWithAnyArgs()
                .PublishEmailNotificationAsync<CardCompletedNotification>(default!);
        }

        private MoveCardCommand Move(Guid cardId, Guid listId, short? position) =>
            new(cardId, listId, position, CardStatus.Active, Guid.NewGuid()) { BoardId = _boardId };

        private Card CardIn(BoardList list)
        {
            var card = new Card
            {
                Id = Guid.NewGuid(),
                Status = CardStatus.Active,
                BoardListId = list.Id,
                BoardList = list,
            };
            _cardRepository.GetWithBoardList(card.Id).Returns(card);
            return card;
        }

        private BoardList List(BoardListCardStatus status) =>
            new() { Id = Guid.NewGuid(), BoardId = _boardId, CardStatus = status, Title = status.ToString() };
    }
}
