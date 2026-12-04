using Harmony.Application.Authorization;
using Harmony.Application.DTO;
using Harmony.Shared.Wrapper;
using Mediator;
using System.ComponentModel.DataAnnotations;

namespace Harmony.Application.Features.Cards.Commands.CreateBacklog;

public class CreateBacklogCommand : IRequest<Result<CardDto>>, IResourceRequest
{
    [Required]
    public string Title { get; set; }
    public Guid BoardId { get; set; }

    [Required]
    public IssueTypeDto IssueType { get; set; }

    public CreateBacklogCommand(string title, Guid boardId)
    {
        Title = title;
        BoardId = boardId;
    }

    RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

    void IResourceRequest.Declare(IResourceDeclaration declaration)
    {
        declaration.Primary(ResourceKind.Board, BoardId);
        declaration.SameBoard(ResourceKind.IssueType, IssueType?.Id);
    }
}
