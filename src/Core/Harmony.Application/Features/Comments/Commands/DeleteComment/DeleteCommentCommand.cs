using Harmony.Application.Authorization;
using Harmony.Application.Models;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Comments.Commands.DeleteComment
{
    public class DeleteCommentCommand : BaseBoardCommand, IRequest<Result<bool>>, IResourceRequest
    {
        public Guid CommentId { get; set; }
        public Guid CardId { get; set; }

        public DeleteCommentCommand(Guid commentId, Guid cardId)
        {
            CommentId = commentId;
            CardId = cardId;
        }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

        void IResourceRequest.Declare(IResourceDeclaration declaration)
        {
            declaration.Primary(ResourceKind.Comment, CommentId);
            declaration.SameBoard(ResourceKind.Card, CardId);
            WritesOwningBoard(declaration);
        }
    }
}
