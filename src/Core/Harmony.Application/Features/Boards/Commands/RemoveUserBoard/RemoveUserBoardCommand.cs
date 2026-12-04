using Harmony.Application.Authorization;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Boards.Commands.RemoveUserBoard
{
    /// <summary>
    /// Command to remove a member for a board
    /// </summary>
    public class RemoveUserBoardCommand : IRequest<Result<RemoveUserBoardResponse>>, IResourceRequest
    {
        public RemoveUserBoardCommand(Guid boardId, string userId)
        {
            BoardId = boardId;
            UserId = userId;
        }

        public Guid BoardId { get; set; }
        public string UserId { get; set; }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.BoardAdmin;

        void IResourceRequest.Declare(IResourceDeclaration declaration) => declaration.Primary(ResourceKind.Board, BoardId);
    }
}
