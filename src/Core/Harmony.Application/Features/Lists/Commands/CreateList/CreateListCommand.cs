using Harmony.Application.Authorization;
using Harmony.Application.DTO;
using Harmony.Shared.Wrapper;
using Mediator;
using System.ComponentModel.DataAnnotations;

namespace Harmony.Application.Features.Lists.Commands.CreateList
{
    public class CreateListCommand : IRequest<Result<BoardListDto>>, IResourceRequest
    {
        [Required]
        public string Name { get; set; }

        public Guid BoardId { get; set; }

        public CreateListCommand(string name, Guid boardId)
        {
            Name = name;
            BoardId = boardId;
        }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

        void IResourceRequest.Declare(IResourceDeclaration declaration) => declaration.Primary(ResourceKind.Board, BoardId);
    }
}
