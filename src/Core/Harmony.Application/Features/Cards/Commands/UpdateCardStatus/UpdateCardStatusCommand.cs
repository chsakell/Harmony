using Harmony.Application.Authorization;
using Harmony.Application.Models;
using Harmony.Domain.Enums;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Cards.Commands.UpdateCardStatus;

public class UpdateCardStatusCommand : BaseBoardCommand, IRequest<Result<bool>>, IResourceRequest
{
    public Guid CardId { get; set; }
    public CardStatus Status { get; set; }

    public UpdateCardStatusCommand(Guid cardId, CardStatus status)
    {
        CardId = cardId;
        Status = status;
    }

    RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

    void IResourceRequest.Declare(IResourceDeclaration declaration)
    {
        declaration.Primary(ResourceKind.Card, CardId);
        WritesOwningBoard(declaration);
    }
}
