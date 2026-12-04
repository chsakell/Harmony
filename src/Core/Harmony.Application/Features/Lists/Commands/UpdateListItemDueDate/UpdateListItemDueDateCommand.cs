using Harmony.Application.Authorization;
using Harmony.Application.Models;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Lists.Commands.UpdateListItemDueDate;

public class UpdateListItemDueDateCommand : BaseBoardCommand, IRequest<Result<bool>>, IResourceRequest
{
    public Guid ListItemId { get; set; }
    public DateTime? DueDate { get; set; }

    public UpdateListItemDueDateCommand(Guid listItemId, DateTime? dueDate)
    {
        ListItemId = listItemId;
        DueDate = dueDate;
    }

    RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

    void IResourceRequest.Declare(IResourceDeclaration declaration)
    {
        declaration.Primary(ResourceKind.CheckListItem, ListItemId);
        WritesOwningBoard(declaration);
    }
}
