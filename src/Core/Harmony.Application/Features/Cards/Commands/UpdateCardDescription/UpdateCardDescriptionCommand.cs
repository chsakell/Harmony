using Harmony.Application.Authorization;
using Harmony.Application.Models;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Cards.Commands.UpdateCardDescription;

public class UpdateCardDescriptionCommand : BaseBoardCommand, IRequest<Result<bool>>, IResourceRequest
{
    public Guid CardId { get; set; }
    public string Description { get; set; }

    public UpdateCardDescriptionCommand(Guid cardId, string description)
    {
        CardId = cardId;
        Description = description;
    }

    RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

    void IResourceRequest.Declare(IResourceDeclaration declaration)
    {
        declaration.Primary(ResourceKind.Card, CardId);
        WritesOwningBoard(declaration);
    }
}
