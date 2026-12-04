using Harmony.Application.Authorization;
using Harmony.Application.Models;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Labels.Commands.RemoveCardLabel;

public class RemoveCardLabelCommand : IRequest<IResult<bool>>, IResourceRequest
{
    public Guid LabelId { get; set; }

    public RemoveCardLabelCommand(Guid labelId)
    {
        LabelId = labelId;
    }

    RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

    void IResourceRequest.Declare(IResourceDeclaration declaration) => declaration.Primary(ResourceKind.Label, LabelId);
}
