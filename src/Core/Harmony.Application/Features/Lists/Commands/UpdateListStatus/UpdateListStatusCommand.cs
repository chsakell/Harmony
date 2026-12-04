using Harmony.Application.Authorization;
using Harmony.Application.Models;
using Harmony.Domain.Enums;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Lists.Commands.ArchiveList;

public class UpdateListStatusCommand : BaseBoardCommand, IRequest<Result<bool>>, IResourceRequest
{
    public Guid ListId { get; set; }
    public BoardListStatus Status { get; set; }

    public UpdateListStatusCommand(Guid listId, BoardListStatus status)
    {
        ListId = listId;
        Status = status;
    }

    RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

    void IResourceRequest.Declare(IResourceDeclaration declaration)
    {
        declaration.Primary(ResourceKind.List, ListId);
        WritesOwningBoard(declaration);
    }
}
