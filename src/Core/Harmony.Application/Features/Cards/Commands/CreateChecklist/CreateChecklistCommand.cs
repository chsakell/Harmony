using Harmony.Application.Authorization;
using Harmony.Application.DTO;
using Harmony.Application.Models;
using Harmony.Shared.Wrapper;
using Mediator;
using System.ComponentModel.DataAnnotations;

namespace Harmony.Application.Features.Cards.Commands.CreateChecklist;

public class CreateCheckListCommand : BaseBoardCommand, IRequest<Result<CheckListDto>>, IResourceRequest
{
    public Guid CardId { get; set; }

    [Required]
    public string Title { get; set; }

    public CreateCheckListCommand()
    {

    }

    public CreateCheckListCommand(Guid cardId, string title)
    {
        CardId = cardId;
        Title = title;
    }

    RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

    void IResourceRequest.Declare(IResourceDeclaration declaration)
    {
        declaration.Primary(ResourceKind.Card, CardId);
        WritesOwningBoard(declaration);
    }
}
