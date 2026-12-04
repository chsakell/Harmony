using Harmony.Application.Authorization;
using Harmony.Application.DTO;
using Harmony.Application.Features.Cards.Commands.AddUserCard;
using Harmony.Application.Models;
using Harmony.Domain.Enums;
using Harmony.Shared.Wrapper;
using Mediator;
using System.ComponentModel.DataAnnotations;

namespace Harmony.Application.Features.Cards.Commands.CreateLink
{
    public class CreateLinkCommand : BaseBoardCommand, IRequest<Result<LinkDetailsDto>>, IResourceRequest
    {
        public CreateLinkCommand(Guid boardId, Guid sourceCardId)
        {
            BoardId = boardId;
            SourceCardId = sourceCardId;
        }

        public Guid SourceCardId { get; set; }

        [Required(ErrorMessage = "Linked issue is required")]
        public Guid? TargetCardId { get; set; }
        public LinkType Type { get; set; }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

        void IResourceRequest.Declare(IResourceDeclaration declaration)
        {
            declaration.Primary(ResourceKind.Card, SourceCardId);
            declaration.VisibleOnly(ResourceKind.Card, TargetCardId);
            WritesOwningBoard(declaration);
        }
    }
}
