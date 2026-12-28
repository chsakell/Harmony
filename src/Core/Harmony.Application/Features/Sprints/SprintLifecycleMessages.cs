namespace Harmony.Application.Features.Sprints
{
    /// <summary>
    /// The refusal texts of the sprint lifecycle actions (spec #56). They are localizer keys, and the tests assert them.
    /// </summary>
    public static class SprintLifecycleMessages
    {
        /// <summary>FR-614: the sprint was deleted while the request waited for the board lock.</summary>
        public const string SprintGone = "The sprint no longer exists";

        /// <summary>FR-615.</summary>
        public const string OnlyIdleStarts = "Only an Idle sprint can be started";

        /// <summary>FR-616.</summary>
        public const string StartNeedsDates = "A sprint needs a start date and an end date to start";

        /// <summary>FR-601.</summary>
        public const string OnlyActiveCompletes = "Only an Active sprint can be completed";

        /// <summary>FR-605.</summary>
        public const string ChooseOpenDestination = "Choose another Idle or Active sprint of this board to move the issues to";

        /// <summary>FR-602.</summary>
        public const string ChooseDestination = "Choose where to move the unfinished issues";

        /// <summary>FR-608.</summary>
        public const string NoOpenList = "The board has no TODO or IN PROGRESS list to move the issues to";

        /// <summary>FR-633.</summary>
        public const string OneDestination = "Choose only one destination for the unfinished issues";

        /// <summary>FR-606.</summary>
        public const string NewSprintNeedsDates =
            "The new sprint needs a start date and an end date, and its start date cannot be after its end date";

        /// <summary>FR-613: the new sprint's insert stored nothing.</summary>
        public const string NewSprintFailed = "The new sprint could not be created";

        /// <summary>FR-618.</summary>
        public const string CompletedKeepsDates = "A completed sprint's dates cannot change";

        /// <summary>FR-620.</summary>
        public const string RunningKeepsStart = "A running sprint's start date cannot change";

        /// <summary>FR-622.</summary>
        public const string RunningKeepsDates = "A running sprint keeps its dates";

        /// <summary>FR-625.</summary>
        public const string OnlyIdleDeletes = "Only an Idle sprint can be deleted";

        /// <summary>FR-624.</summary>
        public const string Deleted = "Sprint has been deleted";
    }
}
