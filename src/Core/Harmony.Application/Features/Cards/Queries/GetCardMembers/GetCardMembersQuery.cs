using Harmony.Application.Authorization;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Cards.Queries.GetCardMembers
{
    public class GetCardMembersQuery : IRequest<Result<List<CardMemberResponse>>>, IResourceRequest
    {
        public Guid CardId { get; set; }

        public GetCardMembersQuery(Guid cardId)
        {
            CardId = cardId;
        }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Read;

        void IResourceRequest.Declare(IResourceDeclaration declaration) => declaration.Primary(ResourceKind.Card, CardId);
    }
}