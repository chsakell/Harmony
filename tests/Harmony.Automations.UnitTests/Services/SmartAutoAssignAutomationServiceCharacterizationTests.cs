using Grpc.Core;
using Hangfire;
using Hangfire.States;
using Hangfire.Storage;
using Harmony.Api.Protos;
using Harmony.Application.Constants;
using Harmony.Application.Contracts.Messaging;
using Harmony.Application.DTO;
using Harmony.Application.DTO.Automation;
using Harmony.Application.Notifications;
using Harmony.Automations.Services;
using Harmony.Automations.UnitTests.TestSupport;
using Harmony.Domain.Enums.Automations;
using NSubstitute;
using Shouldly;
using Xunit;

namespace Harmony.Automations.UnitTests.Services
{
    /// <summary>
    /// <see cref="SmartAutoAssignAutomationService.Process"/> schedules through Hangfire's static
    /// <see cref="BackgroundJob"/>, which reads <see cref="JobStorage.Current"/>. Tests that replace it run alone.
    /// </summary>
    [CollectionDefinition(Name, DisableParallelization = true)]
    public sealed class HangfireStorageCollection
    {
        public const string Name = "Hangfire JobStorage.Current";
    }

    /// <summary>
    /// Records what the "smart auto-assign" automation does today (#57), before R-21 changes it. A created card
    /// schedules a Hangfire job; the job assigns the creator or a chosen user, unless someone is already assigned.
    /// </summary>
    [Trait("Bug", "57")]
    [Collection(HangfireStorageCollection.Name)]
    public sealed class SmartAutoAssignAutomationServiceCharacterizationTests : IDisposable
    {
        private const string CreatorId = "creator";
        private const string ChosenUserId = "chosen";

        private readonly Guid _boardId = Guid.NewGuid();
        private readonly Guid _cardId = Guid.NewGuid();
        private readonly Guid _parentId = Guid.NewGuid();

        private readonly INotificationsPublisher _notificationsPublisher = Substitute.For<INotificationsPublisher>();
        private readonly UserCardService.UserCardServiceClient _userCardServiceClient =
            Substitute.For<UserCardService.UserCardServiceClient>();

        private readonly JobStorage? _previousStorage;
        private readonly List<IState> _scheduledStates = new();

        private readonly SmartAutoAssignAutomationService _service;

        public SmartAutoAssignAutomationServiceCharacterizationTests()
        {
            _previousStorage = TryGetCurrentStorage();

            // A stand-in storage records the state each new job is created in.
            var transaction = Substitute.For<IWriteOnlyTransaction>();
            transaction.SetJobState(Arg.Any<string>(), Arg.Do<IState>(_scheduledStates.Add));
            var connection = Substitute.For<IStorageConnection>();
            connection.CreateExpiredJob(default!, default!, default, default).ReturnsForAnyArgs("job-1");
            connection.CreateWriteTransaction().Returns(transaction);
            var storage = Substitute.For<JobStorage>();
            storage.GetConnection().Returns(connection);
            JobStorage.Current = storage;

            Assigned(_cardId);
            Assigned(_parentId);
            _userCardServiceClient
                .AddUserCardAsync(Arg.Any<AddUserCardRequest>(), Arg.Any<Metadata>(), Arg.Any<DateTime?>(),
                    Arg.Any<CancellationToken>())
                .Returns(GrpcCalls.Answer(new AddUserCardResponse { Success = true }));

            _service = new SmartAutoAssignAutomationService(_notificationsPublisher, _userCardServiceClient);
        }

        public void Dispose() => JobStorage.Current = _previousStorage!;

        /// <summary>Known wrong (R-21): "after 5 minutes" schedules the job 5 seconds ahead.</summary>
        [Fact]
        public async Task Process_After5Minutes_SchedulesTheJob5SecondsAhead_KnownIssue()
        {
            await _service.Process(Automation(AutomationTriggerSchedule.After_5_Minutes), Created());

            ScheduledDelay().ShouldBeInRange(TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(6));
        }

        [Theory]
        [InlineData(AutomationTriggerSchedule.After_15_Minutes, 15 * 60)]
        [InlineData(AutomationTriggerSchedule.After_30_Minutes, 30 * 60)]
        [InlineData(AutomationTriggerSchedule.After_1_Hour, 60 * 60)]
        [InlineData(AutomationTriggerSchedule.After_3_Hours, 3 * 60 * 60)]
        [InlineData(AutomationTriggerSchedule.After_6_Hours, 6 * 60 * 60)]
        [InlineData(AutomationTriggerSchedule.After_1_Day, 24 * 60 * 60)]
        public async Task Process_DelayedTrigger_SchedulesTheJobThatFarAhead(AutomationTriggerSchedule trigger, int seconds)
        {
            await _service.Process(Automation(trigger), Created());

            ScheduledDelay().ShouldBeInRange(TimeSpan.FromSeconds(seconds - 1), TimeSpan.FromSeconds(seconds + 1));
        }

        [Fact]
        public async Task Process_Instantly_SchedulesTheJobForNow()
        {
            await _service.Process(Automation(AutomationTriggerSchedule.Instantly), Created());

            ScheduledDelay().ShouldBeInRange(TimeSpan.FromSeconds(-1), TimeSpan.FromSeconds(1));
        }

        /// <summary>Known wrong (R-21): the service never reads Enabled, so a disabled automation still schedules a job.</summary>
        [Fact]
        public async Task Process_DisabledAutomation_StillSchedulesAJob_KnownIssue()
        {
            var automation = Automation(AutomationTriggerSchedule.Instantly);
            automation.Enabled = false;

            await _service.Process(automation, Created());

            _scheduledStates.OfType<ScheduledState>().Count().ShouldBe(1);
        }

        [Fact]
        public async Task ScheduleAssignee_IssueCreatorOption_AssignsTheCreatorAsATrustedClient()
        {
            await _service.ScheduleAssignee(Automation(option: SmartAutoAssignOption.IssueCreator), Created());

            _ = _userCardServiceClient.Received(1).AddUserCardAsync(
                Arg.Is<AddUserCardRequest>(request => request.BoardId == _boardId.ToString()
                    && request.CardId == _cardId.ToString() && request.UserId == CreatorId),
                Arg.Is<Metadata>(headers => headers.GetValue(ServiceConstants.TrustedClientHeader) == ServiceConstants.HarmonyAutomations),
                Arg.Any<DateTime?>(), Arg.Any<CancellationToken>());
        }

        [Fact]
        public async Task ScheduleAssignee_SpecificUserOption_AssignsThatUser()
        {
            await _service.ScheduleAssignee(Automation(option: SmartAutoAssignOption.SpecificUser), Created());

            _ = _userCardServiceClient.Received(1).AddUserCardAsync(
                Arg.Is<AddUserCardRequest>(request => request.UserId == ChosenUserId),
                Arg.Any<Metadata>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>());
        }

        [Fact]
        public async Task ScheduleAssignee_AssignIfNoneAssignedAndCardIsAssigned_AssignsNobody()
        {
            Assigned(_cardId, "someone");
            var automation = Automation();
            automation.AssignIfNoneAssigned = true;

            await _service.ScheduleAssignee(automation, Created());

            _ = _userCardServiceClient.DidNotReceiveWithAnyArgs().AddUserCardAsync(default!, default, default, TestContext.Current.CancellationToken);
        }

        [Fact]
        public async Task ScheduleAssignee_AssignIfNoneAssignedAndCardIsFree_AssignsTheUser()
        {
            var automation = Automation();
            automation.AssignIfNoneAssigned = true;

            await _service.ScheduleAssignee(automation, Created());

            _ = _userCardServiceClient.ReceivedWithAnyArgs(1).AddUserCardAsync(default!, default, default, TestContext.Current.CancellationToken);
        }

        [Fact]
        public async Task ScheduleAssignee_SubtaskWithAssignedParent_AssignsTheParentsFirstAssignee()
        {
            Assigned(_parentId, "parent-assignee", "second");
            var automation = Automation();
            automation.SetFromParentIfSubtask = true;

            await _service.ScheduleAssignee(automation, Created(parentId: _parentId));

            _ = _userCardServiceClient.Received(1).AddUserCardAsync(
                Arg.Is<AddUserCardRequest>(request => request.UserId == "parent-assignee"),
                Arg.Any<Metadata>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>());
        }

        [Fact]
        public async Task ScheduleAssignee_SubtaskWithUnassignedParent_FallsBackToTheOption()
        {
            var automation = Automation(option: SmartAutoAssignOption.IssueCreator);
            automation.SetFromParentIfSubtask = true;

            await _service.ScheduleAssignee(automation, Created(parentId: _parentId));

            _ = _userCardServiceClient.Received(1).AddUserCardAsync(
                Arg.Is<AddUserCardRequest>(request => request.UserId == CreatorId),
                Arg.Any<Metadata>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>());
        }

        private TimeSpan ScheduledDelay()
        {
            var scheduled = _scheduledStates.OfType<ScheduledState>().ShouldHaveSingleItem();
            return scheduled.EnqueueAt - scheduled.ScheduledAt;
        }

        private void Assigned(Guid cardId, params string[] users)
        {
            var response = new IsCardAssignedResponse { IsAssigned = users.Length > 0 };
            response.Users.AddRange(users);

            _userCardServiceClient
                .IsCardAssignedAsync(Arg.Is<IsCardAssignedRequest>(request => request.CardId == cardId.ToString()),
                    Arg.Any<Metadata>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
                .Returns(GrpcCalls.Answer(response));
        }

        private CardCreatedMessage Created(Guid? parentId = null) =>
            new(_boardId, new CardDto { Id = _cardId, ParentCardId = parentId }, CreatorId);

        private static SmartAutoAssignAutomationDto Automation(
            AutomationTriggerSchedule trigger = AutomationTriggerSchedule.Instantly,
            SmartAutoAssignOption option = SmartAutoAssignOption.SpecificUser) => new()
            {
                Enabled = true,
                RunTriggerAt = trigger,
                Option = option,
                UserId = ChosenUserId,
            };

        private static JobStorage? TryGetCurrentStorage()
        {
            try
            {
                return JobStorage.Current;
            }
            catch (InvalidOperationException)
            {
                return null;
            }
        }
    }
}
