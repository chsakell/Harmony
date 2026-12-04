using Harmony.Application.Authorization;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Labels.Commands.CreateCardLabel;

public class CreateCardLabelCommand : IRequest<IResult<CreateCardLabelResponse>>, IResourceRequest
{
    public CreateCardLabelCommand(Guid boardId, Guid? cardId, string color, string title)
    {
        BoardId = boardId;
        CardId = cardId;
        Color = color;
        Title = title;
    }

    public Guid BoardId { get; set; }
    public Guid? CardId { get; set; }
    public string Color { get; set; }
    public string Title { get; set; }

    RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

    void IResourceRequest.Declare(IResourceDeclaration declaration)
    {
        declaration.Primary(ResourceKind.Board, BoardId);
        declaration.SameBoard(ResourceKind.Card, CardId);
    }
}
