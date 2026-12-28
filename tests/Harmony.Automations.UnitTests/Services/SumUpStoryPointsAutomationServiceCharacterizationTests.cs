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
    /// Records what the "sum up story points" automation does today (#57), before R-21 changes it. It runs only when a
    /// child's story points change; it asks the Api to recalculate the parent and pushes the new total to SignalR.
    /// </summary>
    [Trait("Bug", "57")]
    public class SumUpStoryPointsAutomationServiceCharacterizationTests
    {
        private readonly Guid _boardId = Guid.NewGuid();
        private readonly Guid _parentId = Guid.NewGuid();

        private readonly INotificationsPublisher _notificationsPublisher = Substitute.For<INotificationsPublisher>();
        private readonly CardService.CardServiceClient _cardServiceClient = Substitute.For<CardService.CardServiceClient>();

        private readonly SumUpStoryPointsAutomationService _service;

        public SumUpStoryPointsAutomationServiceCharacterizationTests()
        {
            _cardServiceClient
                .GetCardAsync(Arg.Any<CardFilterRequest>(), Arg.Any<Metadata>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
                .Returns(GrpcCalls.Answer(new CardResponse
                {
                    Found = true,
                    Card = new Card { CardId = _parentId.ToString(), IssueType = "Story" },
                }));

            _cardServiceClient
                .SyncParentStoryPointsAsync(Arg.Any<SyncParentCardStoryPointsRequest>(), Arg.Any<Metadata>(),
                    Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
                .Returns(GrpcCalls.Answer(new SyncParentCardStoryPointsResponse { Success = true, TotalStoryPoints = 13 }));

            _service = new SumUpStoryPointsAutomationService(_notificationsPublisher, _cardServiceClient);
        }

        [Fact]
        public async Task Process_ChildStoryPointsChanged_SyncsTheParentAndPublishesItsTotalToSignalR()
        {
            await _service.Process(Automation(), ChildChanged());

            _ = _cardServiceClient.Received(1).GetCardAsync(
                Arg.Is<CardFilterRequest>(request => request.CardId == _parentId.ToString() && request.Children),
                Arg.Any<Metadata>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>());
            _ = _cardServiceClient.Received(1).SyncParentStoryPointsAsync(
                Arg.Is<SyncParentCardStoryPointsRequest>(request => request.CardId == _parentId.ToString()),
                Arg.Any<Metadata>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>());
            await _notificationsPublisher.Received(1).PublishMessageAsync(
                Arg.Is<CardStoryPointsChangedMessage>(message =>
                    message.BoardId == _boardId && message.CardId == _parentId && message.StoryPoints == 13
                    && message.ParentCardId == null),
                NotificationType.CardStoryPointsChanged, BrokerConstants.RoutingKeys.SignalR);
        }

        [Fact]
        public async Task Process_CardWithoutParent_DoesNothing()
        {
            await _service.Process(Automation(), new CardStoryPointsChangedMessage(_boardId, Guid.NewGuid(), 3, null));

            _cardServiceClient.ReceivedCalls().ShouldBeEmpty();
            _notificationsPublisher.ReceivedCalls().ShouldBeEmpty();
        }

        [Fact]
        public async Task Process_ParentNotFound_DoesNotSync()
        {
            _cardServiceClient
                .GetCardAsync(Arg.Any<CardFilterRequest>(), Arg.Any<Metadata>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
                .Returns(GrpcCalls.Answer(new CardResponse { Found = false }));

            await _service.Process(Automation(), ChildChanged());

            _ = _cardServiceClient.DidNotReceiveWithAnyArgs().SyncParentStoryPointsAsync(default!, default, default, TestContext.Current.CancellationToken);
            _notificationsPublisher.ReceivedCalls().ShouldBeEmpty();
        }

        [Fact]
        public async Task Process_ParentTypeNotInTheAutomationsIssueTypes_DoesNotSync()
        {
            await _service.Process(Automation("Epic"), ChildChanged());

            _ = _cardServiceClient.DidNotReceiveWithAnyArgs().SyncParentStoryPointsAsync(default!, default, default, TestContext.Current.CancellationToken);
        }

        [Fact]
        public async Task Process_ParentTypeInTheAutomationsIssueTypes_Syncs()
        {
            await _service.Process(Automation("Epic", "Story"), ChildChanged());

            _ = _cardServiceClient.ReceivedWithAnyArgs(1).SyncParentStoryPointsAsync(default!, default, default, TestContext.Current.CancellationToken);
        }

        [Fact]
        public async Task Process_SyncFails_PublishesNothing()
        {
            _cardServiceClient
                .SyncParentStoryPointsAsync(Arg.Any<SyncParentCardStoryPointsRequest>(), Arg.Any<Metadata>(),
                    Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
                .Returns(GrpcCalls.Answer(new SyncParentCardStoryPointsResponse { Success = false, Error = "failed" }));

            await _service.Process(Automation(), ChildChanged());

            _notificationsPublisher.ReceivedCalls().ShouldBeEmpty();
        }

        /// <summary>Known wrong (R-21): the service never reads Enabled, so a disabled automation still syncs.</summary>
        [Fact]
        public async Task Process_DisabledAutomation_StillSyncs_KnownIssue()
        {
            var automation = Automation();
            automation.Enabled = false;

            await _service.Process(automation, ChildChanged());

            _ = _cardServiceClient.ReceivedWithAnyArgs(1).SyncParentStoryPointsAsync(default!, default, default, TestContext.Current.CancellationToken);
        }

        private CardStoryPointsChangedMessage ChildChanged() =>
            new(_boardId, Guid.NewGuid(), 5, _parentId);

        private static SumUpStoryPointsAutomationDto Automation(params string[] issueTypes) => new()
        {
            Enabled = true,
            IssueTypes = issueTypes,
        };
    }
}
