using Harmony.Application.Authorization;
using Harmony.Application.DTO;
using Harmony.Shared.Wrapper;
using Mediator;
using System.ComponentModel.DataAnnotations;

namespace Harmony.Application.Features.Cards.Commands.UpdateBacklog;

public class UpdateBacklogCommand : IRequest<Result<bool>>, IResourceRequest
{
    public UpdateBacklogCommand(Guid cardId, Guid boardId, string title, IssueTypeDto issueType, short? storyPoints)
    {
        CardId = cardId;
        BoardId = boardId;
        Title = title;
        IssueType = issueType;
        StoryPoints = storyPoints;
    }

    public Guid CardId { get; set; }

    public Guid BoardId { get; set; }

    [Required]
    public string Title { get; set; }

    [Required]
    public IssueTypeDto IssueType { get; set; }

    public short? StoryPoints { get; set; }

    RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

    void IResourceRequest.Declare(IResourceDeclaration declaration)
    {
        declaration.Primary(ResourceKind.Card, CardId);
        declaration.SameBoard(ResourceKind.IssueType, IssueType?.Id);
        declaration.WritesOwningBoardTo(boardId => BoardId = boardId);
    }
}
