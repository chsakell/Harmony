using Harmony.Application.Authorization;
using Harmony.Application.DTO;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Lists.Queries.LoadBoardList
{
    /// <summary>
    /// Query for returning list cards
    /// </summary>
    public class LoadBoardListQuery : IRequest<IResult<List<CardDto>>>, IResourceRequest
    {
        public Guid BoardId { get; set; }
        public Guid BoardListId { get; set; }
        public int PageSize { get; set; } = 5;
        public int Page { get; set; } = 1;
        public Guid? SprintId { get; set; }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Read;

        void IResourceRequest.Declare(IResourceDeclaration declaration) => declaration.Primary(ResourceKind.Board, BoardId);
    }
}