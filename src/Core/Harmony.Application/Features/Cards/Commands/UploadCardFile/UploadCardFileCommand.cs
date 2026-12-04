using Harmony.Application.Authorization;
using Harmony.Application.Requests;
using Harmony.Shared.Wrapper;
using Mediator;

namespace Harmony.Application.Features.Cards.Commands.UploadCardFile
{
    public class UploadCardFileCommand : UploadRequest, IRequest<Result<UploadCardFileResponse>>, IResourceRequest
    {
        public Guid CardId { get; set; }

        RequiredAccess IResourceRequest.RequiredAccess => RequiredAccess.Change;

        void IResourceRequest.Declare(IResourceDeclaration declaration)
        {
            declaration.Primary(ResourceKind.Card, CardId);
            WritesOwningBoard(declaration);
        }
    }
}
