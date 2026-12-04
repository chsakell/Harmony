using Harmony.Application.Authorization;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Workspaces.Queries.GetWorkspaceBoards;

public class GetWorkspaceBoardsQuery : IRequest<IResult<List<GetWorkspaceBoardResponse>>>, IResourceRequest
{
    public Guid WorkspaceId { get; set; }

    public GetWorkspaceBoardsQuery(Guid workspaceId)
    {
        WorkspaceId = workspaceId;
    }

    RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.WorkspaceMember;

    void IResourceRequest.Declare(IResourceDeclaration declaration) => declaration.Primary(ResourceKind.Workspace, WorkspaceId);
}