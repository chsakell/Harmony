using Harmony.Application.Authorization;
using Harmony.Application.Models;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Lists.Commands.UpdateCheckListTitle;

public class UpdateCheckListTitleCommand : BaseBoardCommand, IRequest<Result<bool>>, IResourceRequest
{
    public Guid ListId { get; set; }
    public string Title { get; set; }

    public UpdateCheckListTitleCommand(Guid listId, string title)
    {
        ListId = listId;
        Title = title;
    }

    RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

    void IResourceRequest.Declare(IResourceDeclaration declaration)
    {
        declaration.Primary(ResourceKind.CheckList, ListId);
        WritesOwningBoard(declaration);
    }
}
