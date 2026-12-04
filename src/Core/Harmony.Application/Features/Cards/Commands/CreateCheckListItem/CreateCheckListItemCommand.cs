using Harmony.Application.Authorization;
using Harmony.Application.DTO;
using Harmony.Application.Models;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Cards.Commands.CreateCheckListItem;

public class CreateCheckListItemCommand : BaseBoardCommand, IRequest<Result<CheckListItemDto>>, IResourceRequest
{
    public string Description { get; set; }
    public Guid CheckListId { get; set; }
    public DateTime? DueDate { get; set; }
    public Guid CardId { get; set; }

    public CreateCheckListItemCommand(Guid checkListId, string description, DateTime? dueDate, Guid cardId)
    {
        CheckListId = checkListId;
        Description = description;
        DueDate = dueDate;
        CardId = cardId;
    }

    RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

    void IResourceRequest.Declare(IResourceDeclaration declaration)
    {
        declaration.Primary(ResourceKind.CheckList, CheckListId);
        declaration.SameBoard(ResourceKind.Card, CardId);
        WritesOwningBoard(declaration);
    }
}
