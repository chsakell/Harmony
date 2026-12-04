using Harmony.Application.Authorization;
using Harmony.Application.Models;
using Harmony.Domain.Enums;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Cards.Commands.UpdateCardDates;

public class UpdateCardDatesCommand : BaseBoardCommand, IRequest<Result<bool>>, IResourceRequest
{
    public UpdateCardDatesCommand(Guid cardId, DateTime? startDate, DateTime? dueDate, DueDateReminderType? dueDateReminderType)
    {
        CardId = cardId;
        StartDate = startDate;
        DueDate = dueDate;
        DueDateReminderType = dueDateReminderType;
    }

    public Guid CardId { get; set; }
    public DateTime? StartDate { get; set; }
    public DateTime? DueDate { get; set; }
    public DueDateReminderType? DueDateReminderType { get; set; }

    RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

    void IResourceRequest.Declare(IResourceDeclaration declaration)
    {
        declaration.Primary(ResourceKind.Card, CardId);
        WritesOwningBoard(declaration);
    }
}
