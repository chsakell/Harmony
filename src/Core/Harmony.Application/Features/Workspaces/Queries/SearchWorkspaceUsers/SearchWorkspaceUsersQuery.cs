using Harmony.Application.Authorization;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Workspaces.Queries.SearchWorkspaceUsers
{
    public class SearchWorkspaceUsersQuery : IRequest<IResult<List<SearchWorkspaceUserResponse>>>, IResourceRequest
    {
        public Guid WorkspaceId { get; set; }
        public string SearchTerm { get; set; }

        public SearchWorkspaceUsersQuery(Guid workspaceId, string searchTerm)
        {
            WorkspaceId = workspaceId;
            SearchTerm = searchTerm;
        }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.WorkspaceMember;

        void IResourceRequest.Declare(IResourceDeclaration declaration) => declaration.Primary(ResourceKind.Workspace, WorkspaceId);
    }
}