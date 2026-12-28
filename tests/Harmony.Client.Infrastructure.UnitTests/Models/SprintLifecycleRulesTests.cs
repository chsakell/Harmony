using Harmony.Client.Infrastructure.Models.Board;
using Harmony.Domain.Enums;
using Shouldly;
using Xunit;

namespace Harmony.Client.Infrastructure.UnitTests.Models
{
    /// <summary>The sprint actions, complete dialog and edit dialog rules of the client (spec #56).</summary>
    public class SprintLifecycleRulesTests
    {
        private static readonly DateTime Today = new(2026, 12, 28);

        [Theory]
        [Trait("Requirement", "FR-628")]
        [InlineData(SprintStatus.Idle, true, false, true)]
        [InlineData(SprintStatus.Active, false, true, false)]
        [InlineData(SprintStatus.Completed, false, false, false)]
        public void Actions_PerStatus_StartIdleCompleteActiveDeleteIdle(SprintStatus status, bool start, bool complete, bool delete)
        {
            SprintLifecycleRules.OffersStart(status).ShouldBe(start);
            SprintLifecycleRules.OffersComplete(status).ShouldBe(complete);
            SprintLifecycleRules.OffersDelete(status).ShouldBe(delete);
        }

        [Fact]
        [Trait("Requirement", "FR-629")]
        public void DefaultNewSprintDates_SprintWithDates_TodayPlusLength()
        {
            var (start, end) = SprintLifecycleRules.DefaultNewSprintDates(new DateTime(2026, 12, 1), new DateTime(2026, 12, 15), Today);

            start.ShouldBe(Today);
            end.ShouldBe(new DateTime(2027, 1, 11));
        }

        [Theory]
        [Trait("Requirement", "FR-629")]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(false, false)]
        public void DefaultNewSprintDates_MissingDate_TodayPlus14(bool hasStart, bool hasEnd)
        {
            var (start, end) = SprintLifecycleRules.DefaultNewSprintDates(
                hasStart ? new DateTime(2026, 12, 1) : null, hasEnd ? new DateTime(2026, 12, 5) : null, Today);

            start.ShouldBe(Today);
            end.ShouldBe(Today.AddDays(14));
        }

        [Theory]
        [Trait("Requirement", "FR-629")]
        [InlineData(true)]
        [InlineData(false)]
        public void CanComplete_NewSprintStartAfterEnd_False(bool hasUnfinished)
        {
            SprintLifecycleRules.CanComplete(hasUnfinished, CompletionDestination.NewSprint, Today.AddDays(1), Today).ShouldBeFalse();
        }

        [Theory]
        [Trait("Requirement", "FR-629")]
        [InlineData(false, true)]
        [InlineData(true, false)]
        public void CanComplete_NewSprintDateMissing_False(bool hasStart, bool hasEnd)
        {
            SprintLifecycleRules.CanComplete(true, CompletionDestination.NewSprint,
                hasStart ? Today : null, hasEnd ? Today.AddDays(14) : null).ShouldBeFalse();
        }

        [Fact]
        [Trait("Requirement", "FR-629")]
        public void CanComplete_NewSprintBothDatesInOrder_True()
        {
            SprintLifecycleRules.CanComplete(true, CompletionDestination.NewSprint, Today, Today).ShouldBeTrue();
            SprintLifecycleRules.CanComplete(true, CompletionDestination.NewSprint, Today, Today.AddDays(14)).ShouldBeTrue();
        }

        [Fact]
        [Trait("Requirement", "FR-635")]
        public void CanComplete_UnfinishedNoDestination_False()
        {
            SprintLifecycleRules.CanComplete(true, null, null, null).ShouldBeFalse();
        }

        [Theory]
        [Trait("Requirement", "FR-635")]
        [InlineData(CompletionDestination.Backlog)]
        [InlineData(CompletionDestination.ExistingSprint)]
        public void CanComplete_UnfinishedOneDestination_True(CompletionDestination destination)
        {
            SprintLifecycleRules.CanComplete(true, destination, null, null).ShouldBeTrue();
        }

        [Fact]
        [Trait("Requirement", "FR-635")]
        public void CanComplete_NoUnfinished_TrueWithoutDestination()
        {
            SprintLifecycleRules.CanComplete(false, null, null, null).ShouldBeTrue();
        }

        [Theory]
        [Trait("Requirement", "FR-631")]
        [InlineData(5, "Delete Sprint 7? Its 5 issues will move to the backlog.")]
        [InlineData(1, "Delete Sprint 7? Its 1 issue will move to the backlog.")]
        [InlineData(0, "Delete Sprint 7? It has no issues to move to the backlog.")]
        public void DeleteConfirmation_StatesHowManyIssuesMove(int issues, string expected)
        {
            SprintLifecycleRules.DeleteConfirmation("Sprint 7", issues).ShouldBe(expected);
        }

        [Fact]
        [Trait("Requirement", "FR-630")]
        public void DateFields_Completed_BothReadOnly()
        {
            SprintLifecycleRules.StartDateReadOnly(SprintStatus.Completed, Today).ShouldBeTrue();
            SprintLifecycleRules.StartDateReadOnly(SprintStatus.Completed, null).ShouldBeTrue();
            SprintLifecycleRules.EndDateReadOnly(SprintStatus.Completed).ShouldBeTrue();
        }

        [Fact]
        [Trait("Requirement", "FR-630")]
        public void DateFields_ActiveWithStart_StartReadOnly()
        {
            SprintLifecycleRules.StartDateReadOnly(SprintStatus.Active, Today).ShouldBeTrue();
            SprintLifecycleRules.EndDateReadOnly(SprintStatus.Active).ShouldBeFalse();
        }

        [Fact]
        [Trait("Requirement", "FR-630")]
        public void DateFields_ActiveWithoutStartOrIdle_Editable()
        {
            SprintLifecycleRules.StartDateReadOnly(SprintStatus.Active, null).ShouldBeFalse();
            SprintLifecycleRules.StartDateReadOnly(SprintStatus.Idle, Today).ShouldBeFalse();
            SprintLifecycleRules.EndDateReadOnly(SprintStatus.Idle).ShouldBeFalse();
        }
    }
}
