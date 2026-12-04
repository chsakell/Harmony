using Harmony.Application.Authorization;
using Harmony.Application.Models;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Cards.Commands.UpdateCardTitle;

public class UpdateCardTitleCommand : BaseBoardCommand, IRequest<Result<bool>>, IResourceRequest
{
    public Guid CardId { get; set; }
    public string Title { get; set; }

    public UpdateCardTitleCommand(Guid cardId, string title)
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
