using Harmony.Application.DTO;
using Harmony.Application.Features.Sprints.Commands.CompleteSprint;
using Harmony.Client.Infrastructure.Models.Board;
using Harmony.Shared.Wrapper;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Harmony.Client.Shared.Modals
{
    public partial class CompleteSprintModal
    {
        private bool _processing;
        private static Guid BackLogSprint = Guid.Parse("691dab90-563e-441d-963d-e75f4c4d7c99");
        private static Guid NewSprint = Guid.Parse("7337d664-c1de-4a1b-81f1-f45ab330da0c");

        [CascadingParameter] private IMudDialogInstance MudDialog { get; set; }

        [Parameter]
        public Guid BoardId { get; set; }

        [Parameter]
        public Guid SprintId { get; set; }

        [Parameter]
        public List<CardDto> PendingCards { get; set; }

        [Parameter]
        public List<SprintDto> AvailableSprints { get; set; }

        /// <summary>The completing sprint's start date, for the new sprint's default length (FR-629).</summary>
        [Parameter]
        public DateTime? SprintStartDate { get; set; }

        /// <summary>The completing sprint's end date, for the new sprint's default length (FR-629).</summary>
        [Parameter]
        public DateTime? SprintEndDate { get; set; }

        private SprintDto _moveToSprint;
        private SprintDto _backLogSprint = new SprintDto() { Id = BackLogSprint, Name = "Backlog" };
        private SprintDto _newSprint = new SprintDto() { Id = NewSprint, Name = "New sprint" };
        private DateTime? _newSprintStartDate;
        private DateTime? _newSprintEndDate;

        protected override void OnInitialized()
        {
            (_newSprintStartDate, _newSprintEndDate) =
                SprintLifecycleRules.DefaultNewSprintDates(SprintStartDate, SprintEndDate, DateTime.Today);
        }

        private CompletionDestination? Destination =>
            _moveToSprint == null ? null
            : _moveToSprint.Id == BackLogSprint ? CompletionDestination.Backlog
            : _moveToSprint.Id == NewSprint ? CompletionDestination.NewSprint
            : CompletionDestination.ExistingSprint;

        private bool CanComplete => !_processing && SprintLifecycleRules.CanComplete(
            PendingCards.Any(), Destination, _newSprintStartDate, _newSprintEndDate);

        private void Cancel()
        {
            MudDialog.Cancel();
        }

        private async Task CompleteSprint()
        {
            _processing = true;

            var destination = Destination;
            var createNewSprint = destination == CompletionDestination.NewSprint;

            var result = await _sprintManager
                .CompleteSprint(new CompleteSprintCommand(BoardId, SprintId)
                {
                    MoveToBacklog = destination == CompletionDestination.Backlog,
                    CreateNewSprint = createNewSprint,
                    MoveToSprintId = destination == CompletionDestination.ExistingSprint ? _moveToSprint.Id : null,
                    NewSprintStartDate = createNewSprint ? _newSprintStartDate : null,
                    NewSprintEndDate = createNewSprint ? _newSprintEndDate : null,
                });

            DisplayMessage(result);

            _processing = false;

            // A 409 means the page is stale (another user changed the sprint or the destination): close, so the
            // page reloads (FR-628). An input refusal keeps the dialog open to correct the choice.
            if (result.Succeeded || result.Code == ResultCode.Conflict)
            {
                MudDialog.Close(result.Succeeded);
            }
        }

        Func<SprintDto, string> converter = p =>
        {
            return p?.Name ?? "Move pending issues to";
        };

        private void DisplayMessage(IResult result)
        {
            if (result == null)
            {
                return;
            }

            var severity = result.Succeeded ? Severity.Success : Severity.Error;

            foreach (var message in result.Messages)
            {
                _snackBar.Add(message, severity);
            }
        }
    }
}
