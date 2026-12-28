using Harmony.Application.Features.Boards.Commands.CreateSprint;
using Harmony.Client.Infrastructure.Models.Board;
using Harmony.Domain.Enums;
using Harmony.Shared.Wrapper;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Harmony.Client.Shared.Modals
{
    public partial class CreateEditSprintModal
    {
        private bool _processing;
        [CascadingParameter] private IMudDialogInstance MudDialog { get; set; }

        [Parameter]
        public CreateEditSprintCommand CreateEditSprintCommandModel { get; set; }

        /// <summary>The edited sprint's status; empty when creating a sprint (FR-630).</summary>
        [Parameter]
        public SprintStatus? Status { get; set; }

        private bool _startDateReadOnly;
        private bool _endDateReadOnly;

        protected override void OnInitialized()
        {
            // Decided once from the stored dates, so emptying the start date does not unlock it (FR-630).
            if (Status.HasValue)
            {
                _startDateReadOnly = SprintLifecycleRules.StartDateReadOnly(Status.Value, CreateEditSprintCommandModel.StartDate);
                _endDateReadOnly = SprintLifecycleRules.EndDateReadOnly(Status.Value);
            }
        }

        private string? DateHelperText(bool readOnly)
        {
            if (!readOnly)
            {
                return null;
            }

            return Status == SprintStatus.Completed
                ? _localizer["A completed sprint keeps its dates"].Value
                : _localizer["A running sprint keeps its start date"].Value;
        }

        private void Cancel()
        {
            MudDialog.Cancel();
        }

        private async Task SubmitAsync()
        {
            _processing = true;

            var result = await _boardManager.CreateSprintAsync(CreateEditSprintCommandModel);

            MudDialog.Close(result.Data);

            DisplayMessage(result);

            _processing = false;
        }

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
