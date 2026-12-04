using Harmony.Application.Authorization;
using Harmony.Shared.Wrapper;
using Mediator;
using System.ComponentModel.DataAnnotations;

namespace Harmony.Application.Features.Comments.Commands.UpdateComment
{
    public class UpdateCommentCommand : IRequest<Result<bool>>, IResourceRequest
    {
        public UpdateCommentCommand(Guid commentId, string text)
        {
            CommentId = commentId;
            Text = text;
        }

        public Guid CommentId { get; set; }

        [Required]
        public string Text { get; set; }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

        void IResourceRequest.Declare(IResourceDeclaration declaration) => declaration.Primary(ResourceKind.Comment, CommentId);
    }
}
