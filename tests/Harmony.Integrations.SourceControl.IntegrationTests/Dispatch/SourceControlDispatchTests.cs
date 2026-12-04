using Harmony.Application.Contracts.Repositories;
using Harmony.Application.Features.SourceControl.Commands.CreateBranch;
using Harmony.Application.Features.SourceControl.Commands.DeleteBranch;
using Harmony.Domain.SourceControl;
using Harmony.Integrations.SourceControl.IntegrationTests.Harness;
using Harmony.Shared.Wrapper;
using Mediator;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Shouldly;
using Xunit;

namespace Harmony.Integrations.SourceControl.IntegrationTests.Dispatch
{
    /// <summary>
    /// The SourceControl host's own dispatcher (spec #46, FR-421, FR-423), run with its real handlers and a substituted
    /// repository in place of MongoDB.
    /// </summary>
    public sealed class SourceControlDispatchTests : IAsyncDisposable
    {
        private const string BranchName = "HAR-1-add-tests";
        private const string RepositoryId = "repository-1";

        private readonly ISourceControlRepository repository = Substitute.For<ISourceControlRepository>();
        private readonly SourceControlFactory factory;

        public SourceControlDispatchTests()
        {
            factory = SourceControlFactory.WithDispatcher(repository);
        }

        public ValueTask DisposeAsync() => factory.DisposeAsync();

        /// <summary><c>GithubController</c> sends each webhook command through a variable typed as the interface.</summary>
        [Fact]
        [Trait("Requirement", "FR-421")]
        public async Task Send_ThroughInterfaceTypedVariable_HandlerRunsOnce()
        {
            repository.GetBranch(BranchName, RepositoryId).Returns(new Branch { Name = BranchName, RepositoryId = RepositoryId });
            repository.DeleteBranch(BranchName).Returns(true);
            using var scope = factory.Services.CreateScope();
            IRequest<Result<bool>> command = new DeleteBranchCommand { Name = BranchName, RepositoryId = RepositoryId };

            var result = await scope.ServiceProvider.GetRequiredService<IMediator>().Send(command, TestContext.Current.CancellationToken);

            result.Succeeded.ShouldBeTrue(string.Join(", ", result.Messages));
            await repository.Received(1).GetBranch(BranchName, RepositoryId);
            await repository.Received(1).DeleteBranch(BranchName);
        }

        [Fact]
        [Trait("Requirement", "FR-423")]
        public void Host_EverySourceControlRequest_HasHandler()
        {
            var requests = typeof(CreateBranchCommand).Assembly.GetTypes()
                .Where(type => type.IsClass && !type.IsAbstract && typeof(IBaseRequest).IsAssignableFrom(type))
                .ToList();
            using var scope = factory.Services.CreateScope();

            var withoutHandler = requests
                .Where(request => scope.ServiceProvider.GetService(HandlerType(request)) is null)
                .Select(request => request.FullName)
                .ToList();

            requests.Count.ShouldBe(6);
            withoutHandler.ShouldBeEmpty("No handler is registered for: " + string.Join(", ", withoutHandler));
        }

        /// <summary><c>IRequestHandler&lt;TRequest, TResponse&gt;</c> for a request type.</summary>
        private static Type HandlerType(Type request)
        {
            var response = request.GetInterfaces()
                .Single(contract => contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(IRequest<>))
                .GetGenericArguments()[0];
            return typeof(IRequestHandler<,>).MakeGenericType(request, response);
        }
    }
}
