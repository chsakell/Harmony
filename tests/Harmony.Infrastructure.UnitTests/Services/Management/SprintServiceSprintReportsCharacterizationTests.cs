using Harmony.Application.Contracts.Repositories;
using Harmony.Domain.Entities;
using Harmony.Domain.Enums;
using Harmony.Infrastructure.Services.Management;
using Harmony.Infrastructure.UnitTests.TestSupport;
using NSubstitute;
using Shouldly;
using Xunit;

namespace Harmony.Infrastructure.UnitTests.Services.Management
{
    /// <summary>
    /// Characterization tests (#57, roadmap R-05): they record what the sprint reports show today, so R-19 changes
    /// them on purpose. A test whose name ends in <c>_KnownIssue</c> pins a defect listed in <c>docs/roadmap.md</c>.
    /// </summary>
    [Trait("Bug", "57")]
    public class SprintServiceSprintReportsCharacterizationTests
    {
        private static readonly DateTime Monday = new(2026, 12, 7);
        private static readonly DateTime Friday = new(2026, 12, 11);

        private readonly Guid _sprintId = Guid.NewGuid();
        private readonly IssueType _story = new() { Id = Guid.NewGuid(), Summary = "Story" };
        private readonly IssueType _bug = new() { Id = Guid.NewGuid(), Summary = "Bug" };
        private readonly List<Card> _cards = [];
        private readonly Sprint _sprint;

        private readonly ISprintRepository _sprintRepository = Substitute.For<ISprintRepository>();
        private readonly ICardRepository _cardRepository = Substitute.For<ICardRepository>();
        private readonly SprintService _service;

        public SprintServiceSprintReportsCharacterizationTests()
        {
            _sprint = new Sprint
            {
                Id = _sprintId,
                Name = "Sprint 1",
                StartDate = Monday,
                EndDate = Friday,
                Status = SprintStatus.Active,
            };
            _sprintRepository.GetSprint(_sprintId).Returns(_sprint);
            _cardRepository.Entities.Returns(_ => _cards.AsAsyncQueryable());

            _service = new SprintService(_sprintRepository, _cardRepository);
        }

        [Fact]
        public async Task GetSprintReports_UnknownSprint_ReturnsNull()
        {
            (await _service.GetSprintReports(Guid.NewGuid())).ShouldBeNull();
        }

        [Fact]
        public async Task GetSprintReports_SprintWithoutDates_ReturnsNull()
        {
            _sprint.EndDate = null;
            AddCard(_story, storyPoints: 3);

            (await _service.GetSprintReports(_sprintId)).ShouldBeNull();
        }

        [Fact]
        public async Task GetSprintReports_NoStoryPoints_ReturnsNull()
        {
            AddCard(_story, storyPoints: null);

            (await _service.GetSprintReports(_sprintId)).ShouldBeNull();
        }

        [Fact]
        public async Task GetSprintReports_BurnsDownCompletedPointsOnTheirCompletionDay()
        {
            AddCard(_story, storyPoints: 4, completed: Monday.AddDays(1).AddHours(15));
            AddCard(_story, storyPoints: 6);
            AddCard(_bug, storyPoints: null);
            AddCard(_story, storyPoints: 5, sprintId: Guid.NewGuid());

            var report = (await _service.GetSprintReports(_sprintId)).ShouldNotBeNull();

            report.TotalStoryPoints.ShouldBe(10);
            report.RemainingStoryPoints.ShouldBe(6);
            report.Sprint.Id.ShouldBe(_sprintId);
            report.BurnDownReport.Dates.ShouldBe(
                Enumerable.Range(0, 5).Select(offset => Monday.AddDays(offset).ToString("MMM dd")));
            report.BurnDownReport.RemainingStoryPoints.ShouldBe([10, 6, 6, 6, 6]);
            // The guide line falls evenly over the work days after the first: 10 points / 4 days.
            report.BurnDownReport.GuideLineStoryPoints.ShouldBe([10, 7.5, 5, 2.5, 0]);
        }

        [Fact]
        public async Task GetSprintReports_GuideLineStaysFlatAtTheWeekend()
        {
            _sprint.EndDate = Monday.AddDays(7);
            AddCard(_story, storyPoints: 5);

            var report = (await _service.GetSprintReports(_sprintId)).ShouldNotBeNull();

            // Mon to the next Mon: 6 work days, so 1 point a day; Saturday and Sunday keep Friday's value.
            report.BurnDownReport.GuideLineStoryPoints.ShouldBe([5, 4, 3, 2, 1, 1, 1, 0]);
        }

        [Fact]
        public async Task GetSprintReports_CountsIssuesPerType()
        {
            AddCard(_story, storyPoints: 1);
            AddCard(_story, storyPoints: 2);
            AddCard(_bug, storyPoints: 3);

            var overview = (await _service.GetSprintReports(_sprintId)).ShouldNotBeNull().IssuesOverviewReport;

            overview.TotalIssues.ShouldBe(3);
            overview.IssueTypes.ShouldBe(["Story", "Bug"]);
            overview.TotalIssuesPerType.ShouldBe([2, 1]);
        }

        [Fact]
        public async Task GetSprintReports_CountsArchivedIssues_KnownIssue()
        {
            // R-19: archived issues should not count towards the sprint's scope.
            AddCard(_story, storyPoints: 3);
            AddCard(_story, storyPoints: 8, status: CardStatus.Archived);

            var report = (await _service.GetSprintReports(_sprintId)).ShouldNotBeNull();

            report.TotalStoryPoints.ShouldBe(11);
            report.IssuesOverviewReport.TotalIssues.ShouldBe(2);
        }

        [Fact]
        public async Task GetSprintReports_OneWorkDaySprintDividesByZero_KnownIssue()
        {
            // R-19: a one-workday sprint divides by (work days - 1); the guide line falls to minus infinity.
            _sprint.StartDate = Monday.AddDays(-1);
            _sprint.EndDate = Monday;
            AddCard(_story, storyPoints: 5);

            var report = (await _service.GetSprintReports(_sprintId)).ShouldNotBeNull();

            report.BurnDownReport.GuideLineStoryPoints.ShouldBe([5, double.NegativeInfinity]);
        }

        [Fact]
        public async Task GetSprintReports_IssueWithoutTypeThrows_KnownIssue()
        {
            // R-19: an issue without a type should not crash the report.
            AddCard(null, storyPoints: 5);

            await Should.ThrowAsync<NullReferenceException>(() => _service.GetSprintReports(_sprintId));
        }

        private void AddCard(IssueType? issueType, short? storyPoints, DateTime? completed = null,
            CardStatus status = CardStatus.Active, Guid? sprintId = null) =>
            _cards.Add(new Card
            {
                Id = Guid.NewGuid(),
                SprintId = sprintId ?? _sprintId,
                IssueType = issueType!,
                IssueTypeId = issueType?.Id,
                StoryPoints = storyPoints,
                DateCompleted = completed,
                Status = status,
            });
    }
}
