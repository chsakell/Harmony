using Harmony.Application.Authorization;
using Harmony.Application.DTO;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Cards.Queries.GetLabels
{
    /// <summary>
    /// Query for returning card labels
    /// </summary>
    public class GetCardLabelsQuery : IRequest<IResult<List<LabelDto>>>, IResourceRequest
    {
        public Guid CardId { get; set; }

        public GetCardLabelsQuery(Guid cardId)
        {
            CardId = cardId;
        }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Read;

        void IResourceRequest.Declare(IResourceDeclaration declaration) => declaration.Primary(ResourceKind.Card, CardId);
    }
}