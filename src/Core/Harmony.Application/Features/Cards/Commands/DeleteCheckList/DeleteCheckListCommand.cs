using Harmony.Application.Authorization;
using Harmony.Application.Models;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Cards.Commands.DeleteChecklist;

public class DeleteCheckListCommand : BaseBoardCommand, IRequest<Result<bool>>, IResourceRequest
{
    public Guid CheckListId { get; set; }

    public DeleteCheckListCommand(Guid checkListId)
    {
        CheckListId = checkListId;
    }

    RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

    void IResourceRequest.Declare(IResourceDeclaration declaration)
    {
        declaration.Primary(ResourceKind.CheckList, CheckListId);
        WritesOwningBoard(declaration);
    }
}
