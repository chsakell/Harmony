using Harmony.Application.Authorization;
using Harmony.Application.Models;
using Harmony.Shared.Wrapper;
using Mediator;
using System.ComponentModel.DataAnnotations;

namespace Harmony.Application.Features.Comments.Commands.CreateComment
{
    public class CreateCommentCommand : BaseBoardCommand, IRequest<Result<CreateCommentResponse>>, IResourceRequest
    {
        public CreateCommentCommand(Guid cardId, string text)
        {
            CardId = cardId;
            Text = text;
        }

        public CreateCommentCommand()
        {

        }

        public Guid CardId { get; set; }

        [Required]
        public string Text { get; set; }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

        void IResourceRequest.Declare(IResourceDeclaration declaration)
        {
            declaration.Primary(ResourceKind.Card, CardId);
            WritesOwningBoard(declaration);
        }
    }
}
