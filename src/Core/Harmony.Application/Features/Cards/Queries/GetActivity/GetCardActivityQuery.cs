using Harmony.Application.Authorization;
using Harmony.Application.DTO;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Cards.Queries.GetActivity
{
    public class GetCardActivityQuery : IRequest<IResult<List<CardActivityDto>>>, IResourceRequest
    {
        public Guid CardId { get; set; }

        public GetCardActivityQuery(Guid cardId)
        {
            CardId = cardId;
        }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Read;

        void IResourceRequest.Declare(IResourceDeclaration declaration) => declaration.Primary(ResourceKind.Card, CardId);
    }
}