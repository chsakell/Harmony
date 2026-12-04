using Harmony.Application.Authorization;
using Harmony.Application.Features.Boards.Queries.GetBoardUsers;
using Harmony.Domain.Enums;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Boards.Commands.AddUserBoard
{
    /// <summary>
    /// Command to add a user to a board
    /// </summary>
    public class AddUserBoardCommand : IRequest<Result<UserBoardResponse>>, IResourceRequest
    {
        public AddUserBoardCommand(Guid boardId, string userId, UserBoardAccess access)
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
