using Harmony.Application.Constants;
using Harmony.Application.Contracts.Messaging;
using Harmony.Application.Contracts.Repositories;
using Harmony.Application.Contracts.Services;
using Harmony.Application.Contracts.Services.Caching;
using Harmony.Application.Contracts.Services.Management;
using Harmony.Application.Contracts.Services.Search;
using Harmony.Application.DTO;
using Harmony.Application.DTO.Summaries;
using Harmony.Application.Features.Cards.Commands.CreateChildIssue;
using Harmony.Application.Models;
using Harmony.Application.Notifications;
using Harmony.Application.Notifications.SearchIndex;
using Harmony.Domain.Entities;
using Harmony.Domain.Enums;
using Harmony.Infrastructure.UnitTests.TestSupport;
using Harmony.Shared.Constants.Application;
using Harmony.Shared.Wrapper;
using Mediator;
using Microsoft.Extensions.Localization;
using NSubstitute;
using Shouldly;
using Xunit;

namespace Harmony.Application.UnitTests.Features.Cards
{
    /// <summary>
    /// Characterization tests (#57, roadmap R-05): they record what creating a subtask does today, so R-20 changes it
    /// on purpose. A test whose name ends in <c>_KnownIssue</c> pins a defect listed in <c>docs/roadmap.md</c>.
    /// The repository's <c>Entities</c> is an in-memory list here, so the global query filter on child cards
    /// (R-20 notes) does not apply: in the database the parent's children load empty.
    /// </summary>
    [Trait("Bug", "57")]
    public class CreateChildIssueCommandHandlerCharacterizationTests
    {
        private const string UserId = "user-1";
        private const string IndexName = "board-index";

        private readonly Guid _boardId = Guid.NewGuid();
        private readonly Guid _listId = Guid.NewGuid();
        private readonly Guid _subTaskTypeId = Guid.NewGuid();
        private readonly Card _parent;
        private readonly CardSummary _parentSummary = new() { TotalChildren = 1 };

        private readonly ICardRepository _cardRepository = Substitute.For<ICardRepository>();
        private readonly ICurrentUserService _currentUserService = Substitute.For<ICurrentUserService>();
        private readonly IBoardService _boardService = Substitute.For<IBoardService>();
        private readonly INotificationsPublisher _notificationsPublisher = Substitute.For<INotificationsPublisher>();
        private readonly ICardSummaryService _cardSummaryService = Substitute.For<ICardSummaryService>();
        private readonly ISender _sender = Substitute.For<ISender>();
        private readonly IStringLocalizer<CreateChildIssueCommandHandler> _localizer =
            Substitute.For<IStringLocalizer<CreateChildIssueCommandHandler>>();

        private readonly CreateChildIssueCommandHandler _handler;

        public CreateChildIssueCommandHandlerCharacterizationTests()
        {
            _localizer[Arg.Any<string>()].Returns(call => new LocalizedString(call.Arg<string>(), call.Arg<string>()));
            _currentUserService.UserId.Returns(UserId);

            _parent = new Card
            {
                Id = Guid.NewGuid(),
                Title = "Parent story",
                SerialNumber = 7,
                Children = [new Card { Id = Guid.NewGuid() }],
            };
            _cardRepository.Entities.Returns(new[] { _parent }.AsAsyncQueryable());
            _cardRepository.GetNextSerialNumber(_boardId).Returns(12);
            _cardRepository.CreateAsync(Arg.Any<Card>()).Returns(1);

            _sender.Send(Arg.Any<IRequest<IResult<List<IssueTypeDto>>>>(), Arg.Any<CancellationToken>())
                .Returns(new ValueTask<IResult<List<IssueTypeDto>>>(Result<List<IssueTypeDto>>.Success(
                [
                    new IssueTypeDto { Id = Guid.NewGuid(), Summary = "Story" },
                    new IssueTypeDto { Id = _subTaskTypeId, Summary = IssueTypesConstants.SUBTASK },
                ])));

            _cardSummaryService.UpdateCardSummary(_boardId, _parent.Id, Arg.Any<Action<CardSummary>>())
                .Returns(call =>
                {
                    call.Arg<Action<CardSummary>>()(_parentSummary);
                    return Task.CompletedTask;
                });

            _boardService.GetBoardInfo(_boardId)
                .Returns(new BoardInfo { Id = _boardId, Key = "KEY", IndexName = IndexName });

            _handler = new CreateChildIssueCommandHandler(_cardRepository, _currentUserService,
                Substitute.For<ISearchService>(), _boardService, _notificationsPublisher,
                Substitute.For<IIssueTypeRepository>(), _localizer, _cardSummaryService, _sender);
        }

        [Fact]
        public async Task Handle_NoCurrentUser_FailsWithoutCreating()
        {
            _currentUserService.UserId.Returns(string.Empty);

            var result = await _handler.Handle(Create(_parent.Id), TestContext.Current.CancellationToken);

            result.Succeeded.ShouldBeFalse();
            await _cardRepository.DidNotReceiveWithAnyArgs().CreateAsync(default!);
        }

        [Fact]
        public async Task Handle_UnknownParent_Fails()
        {
            var result = await _handler.Handle(Create(Guid.NewGuid()), TestContext.Current.CancellationToken);

            result.Succeeded.ShouldBeFalse();
            await _cardRepository.DidNotReceiveWithAnyArgs().CreateAsync(default!);
        }

        [Fact]
        public async Task Handle_CreatesASubTaskUnderTheParent()
        {
            Card? created = null;
            await _cardRepository.CreateAsync(Arg.Do<Card>(card => created = card));

            var result = await _handler.Handle(Create(_parent.Id), TestContext.Current.CancellationToken);

            result.Succeeded.ShouldBeTrue();
            created.ShouldNotBeNull();
            created.Title.ShouldBe("Subtask");
            created.UserId.ShouldBe(UserId);
            created.ParentCardId.ShouldBe(_parent.Id);
            created.BoardListId.ShouldBe(_listId);
            created.SerialNumber.ShouldBe(12);
            created.IssueTypeId.ShouldBe(_subTaskTypeId);
            _parentSummary.TotalChildren.ShouldBe(2);
        }

        [Fact]
        public async Task Handle_PositionIsTheNumberOfLoadedChildren()
        {
            // R-20: in the database the children load empty, so every subtask gets position 0.
            Card? created = null;
            await _cardRepository.CreateAsync(Arg.Do<Card>(card => created = card));

            await _handler.Handle(Create(_parent.Id), TestContext.Current.CancellationToken);

            created!.Position.ShouldBe((short)_parent.Children.Count);
        }

        [Fact]
        public async Task Handle_BoardWithoutSubTaskType_CreatesTheChildWithoutAType()
        {
            _sender.Send(Arg.Any<IRequest<IResult<List<IssueTypeDto>>>>(), Arg.Any<CancellationToken>())
                .Returns(new ValueTask<IResult<List<IssueTypeDto>>>(Result<List<IssueTypeDto>>.Success(
                    [new IssueTypeDto { Id = Guid.NewGuid(), Summary = "Story" }])));
            Card? created = null;
            await _cardRepository.CreateAsync(Arg.Do<Card>(card => created = card));

            var result = await _handler.Handle(Create(_parent.Id), TestContext.Current.CancellationToken);

            result.Succeeded.ShouldBeTrue();
            created!.IssueTypeId.ShouldBeNull();
        }

        [Fact]
        public async Task Handle_IndexesTheParentInsteadOfTheSubTask_KnownIssue()
        {
            // R-20: the search entry should be the new subtask's; this one overwrites the parent's.
            await _handler.Handle(Create(_parent.Id), TestContext.Current.CancellationToken);

            await _notificationsPublisher.Received(1).PublishSearchIndexNotificationAsync(
                Arg.Is<CardCreatedIndexNotification>(notification =>
                    notification.ObjectID == _parent.Id.ToString()
                    && notification.Title == _parent.Title
                    && notification.SerialKey == "KEY-7"
                    && notification.IssueType == "Child"),
                IndexName);
        }

        [Fact]
        public async Task Handle_PublishesCardCreatedToNotifications()
        {
            await _handler.Handle(Create(_parent.Id), TestContext.Current.CancellationToken);

            await _notificationsPublisher.Received(1).PublishMessageAsync(
                Arg.Is<CardCreatedMessage>(message =>
                    message.BoardId == _boardId && message.Card.ParentCardId == _parent.Id),
                NotificationType.CardCreated,
                BrokerConstants.RoutingKeys.Notifications);
        }

        [Fact]
        public async Task Handle_CreateWritesNothing_FailsWithoutNotifications()
        {
            _cardRepository.CreateAsync(Arg.Any<Card>()).Returns(0);

            var result = await _handler.Handle(Create(_parent.Id), TestContext.Current.CancellationToken);

            result.Succeeded.ShouldBeFalse();
            _notificationsPublisher.ReceivedCalls().ShouldBeEmpty();
            _parentSummary.TotalChildren.ShouldBe(1);
        }

        private CreateChildIssueCommand Create(Guid parentId) =>
            new() { BoardId = _boardId, CardId = parentId, ListId = _listId, Title = "Subtask" };
    }
}
