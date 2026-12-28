using Grpc.Core;
using Harmony.Api.Protos;
using Harmony.Application.Constants;
using Harmony.Application.Contracts.Messaging;
using Harmony.Application.DTO.Automation;
using Harmony.Application.Notifications;
using Harmony.Automations.Services;
using Harmony.Automations.UnitTests.TestSupport;
using Harmony.Domain.Enums;
using NSubstitute;
using Shouldly;
using Xunit;

namespace Harmony.Automations.UnitTests.Services
{
    /// <summary>
    /// Records what the "sync parent and child issues" automation does today (#57), before R-21 changes it. When a
    /// subtask moves, the parent follows once every child is in the destination list and the from/to filters pass.
    /// </summary>
    [Trait("Bug", "57")]
    public class SyncParentAndChildIssuesAutomationServiceCharacterizationTests
    {
        private readonly Guid _boardId = Guid.NewGuid();
        private readonly Guid _parentId = Guid.NewGuid();
        private readonly Guid _todoListId = Guid.NewGuid();
        private readonly Guid _doneListId = Guid.NewGuid();
        private readonly Guid _updateId = Guid.NewGuid();

        private readonly INotificationsPublisher _notificationsPublisher = Substitute.For<INotificationsPublisher>();
        private readonly CardService.CardServiceClient _cardServiceClient = Substitute.For<CardService.CardServiceClient>();

        private readonly SyncParentAndChildIssuesAutomationService _service;

        public SyncParentAndChildIssuesAutomationServiceCharacterizationTests()
        {
            _cardServiceClient
                .MoveCardToListAsync(Arg.Any<MoveCardToListRequest>(), Arg.Any<Metadata>(), Arg.Any<DateTime?>(),
                    Arg.Any<CancellationToken>())
                .Returns(GrpcCalls.Answer(new MoveCardToListResponse { Success = true, NewPosition = 4 }));

            _service = new SyncParentAndChildIssuesAutomationService(_notificationsPublisher, _cardServiceClient);
        }

        [Fact]
        public async Task Process_LastChildReachesTheList_MovesTheParentAndPublishesToSignalR()
        {
            ParentWithChildrenIn(_doneListId, _doneListId);

            await _service.Process(Automation(), ChildMovedTo(_doneListId));

            _ = _cardServiceClient.Received(1).MoveCardToListAsync(
                Arg.Is<MoveCardToListRequest>(request =>
                    request.CardId == _parentId.ToString() && request.BoardListId == _doneListId.ToString()),
                Arg.Any<Metadata>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>());
            await _notificationsPublisher.Received(1).PublishMessageAsync(
                Arg.Is<CardMovedMessage>(message =>
                    message.BoardId == _boardId && message.CardId == _parentId
                    && message.FromPosition == 2 && message.ToPosition == 4
                    && message.MovedFromListId == _todoListId && message.MovedToListId == _doneListId
                    && message.IsCompleted && message.UpdateId == _updateId),
                NotificationType.CardMoved, BrokerConstants.RoutingKeys.SignalR);
        }

        /// <summary>
        /// The Api's card has no status, so every child it returns counts. R-21 says archived children block the
        /// sync; this pins the rule they hit: any child outside the destination list stops the parent.
        /// </summary>
        [Fact]
        public async Task Process_AChildIsInAnotherList_DoesNotMoveTheParent()
        {
            ParentWithChildrenIn(_doneListId, _todoListId);

            await _service.Process(Automation(), ChildMovedTo(_doneListId));

            _ = _cardServiceClient.DidNotReceiveWithAnyArgs().MoveCardToListAsync(default!, default, default, TestContext.Current.CancellationToken);
        }

        [Fact]
        public async Task Process_ParentAlreadyInTheList_DoesNothing()
        {
            ParentWithChildrenIn(_todoListId, _todoListId);

            await _service.Process(Automation(), ChildMovedTo(_todoListId));

            _ = _cardServiceClient.DidNotReceiveWithAnyArgs().MoveCardToListAsync(default!, default, default, TestContext.Current.CancellationToken);
        }

        [Fact]
        public async Task Process_CardWithoutParent_DoesNothing()
        {
            var moved = ChildMovedTo(_doneListId);
            moved.ParentCardId = null;

            await _service.Process(Automation(), moved);

            _cardServiceClient.ReceivedCalls().ShouldBeEmpty();
        }

        [Fact]
        public async Task Process_ParentNotFound_DoesNothing()
        {
            _cardServiceClient
                .GetCardAsync(Arg.Any<CardFilterRequest>(), Arg.Any<Metadata>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
                .Returns(GrpcCalls.Answer(new CardResponse { Found = false }));

            await _service.Process(Automation(), ChildMovedTo(_doneListId));

            _ = _cardServiceClient.DidNotReceiveWithAnyArgs().MoveCardToListAsync(default!, default, default, TestContext.Current.CancellationToken);
        }

        [Fact]
        public async Task Process_ParentNotInAFromStatus_DoesNotMoveIt()
        {
            ParentWithChildrenIn(_doneListId);

            await _service.Process(Automation(from: [Guid.NewGuid().ToString()]), ChildMovedTo(_doneListId));

            _ = _cardServiceClient.DidNotReceiveWithAnyArgs().MoveCardToListAsync(default!, default, default, TestContext.Current.CancellationToken);
        }

        [Fact]
        public async Task Process_DestinationNotAToStatus_DoesNotMoveTheParent()
        {
            ParentWithChildrenIn(_doneListId);

            await _service.Process(Automation(to: [Guid.NewGuid().ToString()]), ChildMovedTo(_doneListId));

            _ = _cardServiceClient.DidNotReceiveWithAnyArgs().MoveCardToListAsync(default!, default, default, TestContext.Current.CancellationToken);
        }

        [Fact]
        public async Task Process_FromAndToStatusesMatch_MovesTheParent()
        {
            ParentWithChildrenIn(_doneListId);

            await _service.Process(Automation(from: [_todoListId.ToString()], to: [_doneListId.ToString()]),
                ChildMovedTo(_doneListId));

            _ = _cardServiceClient.ReceivedWithAnyArgs(1).MoveCardToListAsync(default!, default, default, TestContext.Current.CancellationToken);
        }

        [Fact]
        public async Task Process_MoveFails_PublishesNothing()
        {
            ParentWithChildrenIn(_doneListId);
            _cardServiceClient
                .MoveCardToListAsync(Arg.Any<MoveCardToListRequest>(), Arg.Any<Metadata>(), Arg.Any<DateTime?>(),
                    Arg.Any<CancellationToken>())
                .Returns(GrpcCalls.Answer(new MoveCardToListResponse { Success = false, Error = "failed" }));

            await _service.Process(Automation(), ChildMovedTo(_doneListId));

            _notificationsPublisher.ReceivedCalls().ShouldBeEmpty();
        }

        /// <summary>Known wrong (R-21): the service never reads Enabled, so a disabled automation still moves the parent.</summary>
        [Fact]
        public async Task Process_DisabledAutomation_StillMovesTheParent_KnownIssue()
        {
            ParentWithChildrenIn(_doneListId);
            var automation = Automation();
            automation.Enabled = false;

            await _service.Process(automation, ChildMovedTo(_doneListId));

            _ = _cardServiceClient.ReceivedWithAnyArgs(1).MoveCardToListAsync(default!, default, default, TestContext.Current.CancellationToken);
        }

        private void ParentWithChildrenIn(params Guid[] childListIds)
        {
            var parent = new Card { CardId = _parentId.ToString(), BoardListId = _todoListId.ToString(), Position = 2 };
            parent.Children.AddRange(childListIds.Select(listId =>
                new Card { CardId = Guid.NewGuid().ToString(), BoardListId = listId.ToString() }));

            _cardServiceClient
                .GetCardAsync(Arg.Is<CardFilterRequest>(request => request.CardId == _parentId.ToString() && request.Children),
                    Arg.Any<Metadata>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
                .Returns(GrpcCalls.Answer(new CardResponse { Found = true, Card = parent }));
        }

        private CardMovedMessage ChildMovedTo(Guid listId) => new()
        {
            BoardId = _boardId,
            CardId = Guid.NewGuid(),
            ParentCardId = _parentId,
            MovedFromListId = _todoListId,
            MovedToListId = listId,
            IsCompleted = true,
            UpdateId = _updateId,
        };

        private static SyncParentAndChildIssuesAutomationDto Automation(string[]? from = null, string[]? to = null) => new()
        {
            Enabled = true,
            FromStatuses = from ?? [],
            ToStatuses = to ?? [],
        };
    }
}
