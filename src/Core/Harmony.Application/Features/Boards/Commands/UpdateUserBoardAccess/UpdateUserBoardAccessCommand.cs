using Harmony.Application.Authorization;
using Harmony.Domain.Enums;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Boards.Commands.UpdateUserBoardAccess
{
    /// <summary>
    /// Command to assign access level to a board member
    /// </summary>
    public class UpdateUserBoardAccessCommand : IRequest<Result<UpdateUserBoardAccessResponse>>, IResourceRequest
    {
        public UpdateUserBoardAccessCommand(Guid boardId, string userId, UserBoardAccess access)
        {
            BoardId = boardId;
            UserId = userId;
            Access = access;
        }

        public Guid BoardId { get; set; }
        public string UserId { get; set; }
        public UserBoardAccess Access { get; set; }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.BoardAdmin;

        void IResourceRequest.Declare(IResourceDeclaration declaration) => declaration.Primary(ResourceKind.Board, BoardId);
    }
}
