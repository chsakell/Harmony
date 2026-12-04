using Harmony.Application.Authorization;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Cards.Queries.LoadCard
{
    /// <summary>
    /// Query for loading card
    /// </summary>
    public class LoadCardQuery : IRequest<IResult<LoadCardResponse>>, IResourceRequest
    {
        public Guid CardId { get; set; }

        public LoadCardQuery(Guid cardId)
        {
            CardId = cardId;
        }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Read;

        void IResourceRequest.Declare(IResourceDeclaration declaration) => declaration.Primary(ResourceKind.Card, CardId);
    }
}