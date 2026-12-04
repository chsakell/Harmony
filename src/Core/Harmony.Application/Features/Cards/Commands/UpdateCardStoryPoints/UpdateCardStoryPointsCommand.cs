using Harmony.Application.Authorization;
using Harmony.Application.Models;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Cards.Commands.UpdateCardStoryPoints;

public class UpdateCardStoryPointsCommand : BaseBoardCommand, IRequest<Result<bool>>, IResourceRequest
{
    public UpdateCardStoryPointsCommand(Guid boardId, Guid cardId, short? storyPoints)
    {
        BoardId = boardId;
        CardId = cardId;
        StoryPoints = storyPoints;
    }

    public Guid CardId { get; set; }
    public short? StoryPoints { get; set; }

    RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

    void IResourceRequest.Declare(IResourceDeclaration declaration)
    {
        declaration.Primary(ResourceKind.Card, CardId);
        WritesOwningBoard(declaration);
    }
}
