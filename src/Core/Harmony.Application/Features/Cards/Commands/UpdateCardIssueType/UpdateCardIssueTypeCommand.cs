using Harmony.Application.Authorization;
using Harmony.Application.Models;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Cards.Commands.UpdateCardIssueType;

public class UpdateCardIssueTypeCommand : BaseBoardCommand, IRequest<Result<bool>>, IResourceRequest
{
    public UpdateCardIssueTypeCommand(Guid cardId, Guid issueTypeId)
    {
        CardId = cardId;
        IssueTypeId = issueTypeId;
    }

    public Guid CardId { get; set; }
    public Guid IssueTypeId { get; set; }

    RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

    void IResourceRequest.Declare(IResourceDeclaration declaration)
    {
        declaration.Primary(ResourceKind.Card, CardId);
        declaration.SameBoard(ResourceKind.IssueType, IssueTypeId);
        WritesOwningBoard(declaration);
    }
}