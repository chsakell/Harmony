using Harmony.Domain.Enums.SourceControl;
using Harmony.Shared.Wrapper;
using Mediator;


namespace Harmony.Application.Features.SourceControl.Commands.DeleteBranch
{
    public class DeleteBranchCommand : IRequest<Result<bool>>
    {
        public string Name { get; set; }
        public string RepositoryId { get; set; }
    }
}
