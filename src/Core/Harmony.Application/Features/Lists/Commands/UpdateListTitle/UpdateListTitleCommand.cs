using Harmony.Application.Authorization;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Lists.Commands.UpdateListTitle;

public class UpdateListTitleCommand : IRequest<Result<UpdateListTitleResponse>>, IResourceRequest
{
    public Guid BoardId { get; set; }
    public Guid ListId { get; set; }
    public string Title { get; set; }

    public UpdateListTitleCommand(Guid boardId, Guid listId, string title)
    {
        BoardId = boardId;
        ListId = listId;
        Title = title;
    }

    RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

    void IResourceRequest.Declare(IResourceDeclaration declaration)
    {
        declaration.Primary(ResourceKind.List, ListId);
        declaration.WritesOwningBoardTo(boardId => BoardId = boardId);
    }
}
