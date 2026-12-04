using Harmony.Application.Authorization;
using Harmony.Application.DTO;
using Harmony.Shared.Wrapper;
using Mediator;
using System.ComponentModel.DataAnnotations;

namespace Harmony.Application.Features.Cards.Commands.CreateSprintIssue;

public class CreateSprintIssueCommand : IRequest<Result<CardDto>>, IResourceRequest
{
    public CreateSprintIssueCommand(Guid boardId, Guid sprintId)
    {
        BoardId = boardId;
        SprintId = sprintId;
    }

    public Guid BoardId { get; set; }
    public Guid SprintId { get; set; }

    [Required]
    public string Title { get; set; }

    [Required]
    public IssueTypeDto IssueType { get; set; }
    public Guid BoardListId { get; set; }

    RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

    void IResourceRequest.Declare(IResourceDeclaration declaration)
    {
        declaration.Primary(ResourceKind.Sprint, SprintId);
        declaration.SameBoard(ResourceKind.List, BoardListId);
        declaration.SameBoard(ResourceKind.IssueType, IssueType?.Id);
        declaration.WritesOwningBoardTo(boardId => BoardId = boardId);
    }
}
