using Harmony.Application.Authorization;
using Harmony.Application.Models;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Lists.Commands.UpdateListItemDescription;

public class UpdateListItemDescriptionCommand : BaseBoardCommand, IRequest<Result<bool>>, IResourceRequest
{
    public Guid ListItemId { get; set; }
    public string Description { get; set; }

    public UpdateListItemDescriptionCommand(Guid listItemId, string description)
    {
        ListItemId = listItemId;
        Description = description;
    }

    RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

    void IResourceRequest.Declare(IResourceDeclaration declaration)
    {
        declaration.Primary(ResourceKind.CheckListItem, ListItemId);
        WritesOwningBoard(declaration);
    }
}
