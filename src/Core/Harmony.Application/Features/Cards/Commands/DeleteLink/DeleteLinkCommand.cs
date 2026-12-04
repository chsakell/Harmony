using Harmony.Application.Authorization;
using Harmony.Application.Models;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Cards.Commands.DeleteLink
{
    public class DeleteLinkCommand : BaseBoardCommand, IRequest<Result<List<Guid>>>, IResourceRequest
    {
        public Guid LinkId { get; set; }

        public DeleteLinkCommand(Guid boardId, Guid linkId)
        {
            BoardId = boardId;
            LinkId = linkId;
        }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

        void IResourceRequest.Declare(IResourceDeclaration declaration)
        {
            declaration.Primary(ResourceKind.Link, LinkId);
            WritesOwningBoard(declaration);
        }
    }
}
