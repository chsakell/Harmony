using Harmony.Application.Authorization;
using Harmony.Application.Models;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Lists.Commands.UpdateListItemChecked;

public class UpdateListItemCheckedCommand : BaseBoardCommand, IRequest<Result<bool>>, IResourceRequest
{
    public Guid CardId { get; set; }
    public Guid ListItemId { get; set; }
    public bool IsChecked { get; set; }

    public UpdateListItemCheckedCommand(Guid listItemId, bool isChecked, Guid cardId)
    {
        ListItemId = listItemId;
        IsChecked = isChecked;
        CardId = cardId;
    }

    RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

    void IResourceRequest.Declare(IResourceDeclaration declaration)
    {
        declaration.Primary(ResourceKind.CheckListItem, ListItemId);
        declaration.SameBoard(ResourceKind.Card, CardId);
        WritesOwningBoard(declaration);
    }
}
