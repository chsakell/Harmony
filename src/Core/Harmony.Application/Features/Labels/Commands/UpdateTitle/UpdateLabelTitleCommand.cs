using Harmony.Application.Authorization;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Labels.Commands.UpdateTitle;

public class UpdateLabelTitleCommand : IRequest<IResult>, IResourceRequest
{
    public Guid LabelId { get; set; }
    public string Title { get; set; }

    public UpdateLabelTitleCommand(Guid labelId, string title)
    {
        LabelId = labelId;
        Title = title;
    }

    RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

    void IResourceRequest.Declare(IResourceDeclaration declaration) => declaration.Primary(ResourceKind.Label, LabelId);
}
