using Harmony.Application.Authorization;
using Harmony.Application.DTO;
using Harmony.Application.Models;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Cards.Commands.ToggleCardLabel;

public class ToggleCardLabelCommand : BaseBoardCommand, IRequest<Result<LabelDto>>, IResourceRequest
{
    public Guid CardId { get; set; }
    public Guid LabelId { get; set; }

    public ToggleCardLabelCommand(Guid cardId, Guid labelId)
    {
        CardId = cardId;
        LabelId = labelId;
    }

    RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

    void IResourceRequest.Declare(IResourceDeclaration declaration)
    {
        declaration.Primary(ResourceKind.Card, CardId);
        declaration.SameBoard(ResourceKind.Label, LabelId);
        WritesOwningBoard(declaration);
    }
}
