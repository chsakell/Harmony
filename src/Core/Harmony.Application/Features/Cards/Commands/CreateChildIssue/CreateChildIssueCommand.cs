using Harmony.Application.Authorization;
using Harmony.Application.DTO;
using Harmony.Application.Models;
using Harmony.Shared.Wrapper;
using Mediator;
using System.ComponentModel.DataAnnotations;

namespace Harmony.Application.Features.Cards.Commands.CreateChildIssue;

public class CreateChildIssueCommand : BaseBoardCommand, IRequest<Result<CardDto>>, IResourceRequest
{
    [Required]
    public string Title { get; set; }
    public Guid CardId { get; set; }

    public Guid ListId { get; set; }

    RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

    void IResourceRequest.Declare(IResourceDeclaration declaration)
    {
        declaration.Primary(ResourceKind.Card, CardId);
        declaration.SameBoard(ResourceKind.List, ListId);
        WritesOwningBoard(declaration);
    }
}
