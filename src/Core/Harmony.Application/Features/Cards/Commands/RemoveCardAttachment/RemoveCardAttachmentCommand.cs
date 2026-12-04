using Harmony.Application.Authorization;
using Harmony.Application.Models;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Cards.Commands.RemoveCardAttachment
{
    public class RemoveCardAttachmentCommand : BaseBoardCommand, IRequest<Result<RemoveCardAttachmentResponse>>, IResourceRequest
    {
        public RemoveCardAttachmentCommand(Guid cardId, Guid attachmentId)
        {
            CardId = cardId;
            AttachmentId = attachmentId;
        }

        public Guid CardId { get; set; }
        public Guid AttachmentId { get; set; }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

        void IResourceRequest.Declare(IResourceDeclaration declaration)
        {
            declaration.Primary(ResourceKind.Card, CardId);
            declaration.SameBoard(ResourceKind.Attachment, AttachmentId);
            WritesOwningBoard(declaration);
        }
    }
}
