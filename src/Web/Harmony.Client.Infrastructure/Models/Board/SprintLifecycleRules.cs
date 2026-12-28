using Harmony.Domain.Enums;

namespace Harmony.Client.Infrastructure.Models.Board
{
    /// <summary>Where the complete dialog moves a sprint's unfinished issues (spec #56).</summary>
    public enum CompletionDestination
    {
        Backlog,
        ExistingSprint,
        NewSprint,
    }

    /// <summary>
    /// The client's sprint lifecycle rules (spec #56): which actions a sprint offers, when the complete dialog may
    /// send, the new sprint's default dates and which dates the edit dialog locks. The Api enforces the same rules;
    /// these only keep the user from sending a request it would refuse.
    /// </summary>
    public static class SprintLifecycleRules
    {
        /// <summary>The length of the new sprint when the completing sprint lacks a date (FR-629).</summary>
        public const int DefaultSprintDays = 14;

        /// <summary>FR-628: only an Idle sprint can be started.</summary>
        public static bool OffersStart(SprintStatus status) => status == SprintStatus.Idle;

        /// <summary>FR-628: only an Active sprint can be completed.</summary>
        public static bool OffersComplete(SprintStatus status) => status == SprintStatus.Active;

        /// <summary>FR-628: only an Idle sprint can be deleted.</summary>
        public static bool OffersDelete(SprintStatus status) => status == SprintStatus.Idle;

        /// <summary>
        /// FR-629: the new sprint starts today and lasts as long as the completing sprint (its end date minus its
        /// start date), or <see cref="DefaultSprintDays"/> when either date is empty.
        /// </summary>
        public static (DateTime Start, DateTime End) DefaultNewSprintDates(DateTime? start, DateTime? end, DateTime today)
        {
            var days = start.HasValue && end.HasValue
                ? (end.Value.Date - start.Value.Date).Days
                : DefaultSprintDays;

            return (today.Date, today.Date.AddDays(days));
        }

        /// <summary>
        /// FR-635 and FR-629: a sprint with unfinished issues needs a destination; a new sprint needs both dates,
        /// with the start not later than the end.
        /// </summary>
        public static bool CanComplete(bool hasUnfinishedIssues, CompletionDestination? destination,
            DateTime? newSprintStart, DateTime? newSprintEnd)
        {
            if (destination == CompletionDestination.NewSprint)
            {
                return newSprintStart.HasValue && newSprintEnd.HasValue
                    && newSprintStart.Value.Date <= newSprintEnd.Value.Date;
            }

            return destination.HasValue || !hasUnfinishedIssues;
        }

        /// <summary>FR-631: the delete confirmation, stating how many issues move to the backlog.</summary>
        public static string DeleteConfirmation(string sprintName, int issues) => issues switch
        {
            0 => $"Delete {sprintName}? It has no issues to move to the backlog.",
            1 => $"Delete {sprintName}? Its 1 issue will move to the backlog.",
            _ => $"Delete {sprintName}? Its {issues} issues will move to the backlog.",
        };

        /// <summary>FR-630: a Completed sprint keeps its dates; an Active sprint keeps a stored start date.</summary>
        public static bool StartDateReadOnly(SprintStatus status, DateTime? storedStart) =>
            status == SprintStatus.Completed || (status == SprintStatus.Active && storedStart.HasValue);

        /// <summary>FR-630: a Completed sprint keeps its dates.</summary>
        public static bool EndDateReadOnly(SprintStatus status) => status == SprintStatus.Completed;
    }
}
