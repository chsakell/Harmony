using Harmony.Application.Authorization;
using Harmony.Application.DTO;
using Harmony.Shared.Wrapper;
using Mediator;
using System.ComponentModel.DataAnnotations;

namespace Harmony.Application.Features.Cards.Commands.CreateCard;

public class CreateCardCommand : IRequest<Result<CardDto>>, IResourceRequest
{
    [Required]
    public string Title { get; set; }
    public Guid BoardId { get; set; }
    public Guid ListId { get; set; }

    [Required]
    public IssueTypeDto IssueType { get; set; }
    public Guid? SprintId { get; set; }

    public CreateCardCommand(string title, Guid boardId, Guid listId)
    {
        Title = title;
        BoardId = boardId;
        ListId = listId;
    }

    RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

    void IResourceRequest.Declare(IResourceDeclaration declaration)
    {
        declaration.Primary(ResourceKind.Board, BoardId);
        declaration.SameBoard(ResourceKind.List, ListId);
        declaration.SameBoard(ResourceKind.Sprint, SprintId);
        declaration.SameBoard(ResourceKind.IssueType, IssueType?.Id);
    }
}
