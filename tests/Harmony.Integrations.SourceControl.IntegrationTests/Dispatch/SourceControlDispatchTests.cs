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
    /// The SourceControl host's own dispatcher (spec #46, FR-421, FR-423, NFR-406), run with its real handlers and a substituted
    /// repository in place of MongoDB.
    /// </summary>
    public sealed class SourceControlDispatchTests : IAsyncDisposable
    {
        private const string BranchName = "HAR-1-add-tests";
        private const string RepositoryId = "repository-1";

        /// <summary>The generated dispatcher class, which is internal to the host.</summary>
        private const string GeneratedMediator = "Mediator.Mediator";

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
                .Where(type => type.IsClass && !type.IsAbstract && !type.IsGenericTypeDefinition && typeof(IBaseRequest).IsAssignableFrom(type))
                .ToList();
            using var scope = factory.Services.CreateScope();

            var withoutHandler = requests
                .Where(request => scope.ServiceProvider.GetService(HandlerType(request)) is null)
                .Select(request => request.FullName)
                .ToList();

            requests.Count.ShouldBe(6);
            withoutHandler.ShouldBeEmpty("No handler is registered for: " + string.Join(", ", withoutHandler));
        }

        /// <summary>The handlers and the dispatcher live for one request scope, as in the Api and Automations.</summary>
        [Fact]
        [Trait("Requirement", "NFR-406")]
        public void Host_Handlers_AreScoped()
        {
            _ = factory.Services;

            var dispatch = factory.ServiceDescriptors
                .Where(descriptor => IsHandlerService(descriptor.ServiceType) || IsDispatcherService(descriptor.ServiceType))
                .ToList();

            dispatch.Count(descriptor => IsClosed(descriptor.ServiceType, typeof(IRequestHandler<,>))).ShouldBe(6);
            dispatch.ShouldContain(descriptor => descriptor.ServiceType == typeof(IMediator));
            dispatch.ShouldContain(descriptor => descriptor.ServiceType.FullName == GeneratedMediator);
            dispatch.Where(descriptor => descriptor.Lifetime != ServiceLifetime.Scoped)
                .Select(descriptor => $"{descriptor.ServiceType.Name}: {descriptor.Lifetime}")
                .ShouldBeEmpty();
        }

        /// <summary><c>IRequestHandler&lt;TRequest, TResponse&gt;</c> for a request type.</summary>
        private static Type HandlerType(Type request)
        {
            var response = request.GetInterfaces().Single(contract => IsClosed(contract, typeof(IRequest<>))).GetGenericArguments()[0];
            return typeof(IRequestHandler<,>).MakeGenericType(request, response);
        }

        /// <summary>A handler's interface, or a handler class registered as itself.</summary>
        private static bool IsHandlerService(Type type) =>
            IsClosed(type, typeof(IRequestHandler<,>)) || (type.IsClass && type.GetInterfaces().Any(contract => IsClosed(contract, typeof(IRequestHandler<,>))));

        /// <summary>The generated dispatcher, and the interfaces it is resolved through.</summary>
        private static bool IsDispatcherService(Type type) =>
            type == typeof(IMediator) || type == typeof(ISender) || type == typeof(IPublisher) || type.FullName == GeneratedMediator;

        private static bool IsClosed(Type type, Type genericDefinition) =>
            type.IsGenericType && !type.IsGenericTypeDefinition && type.GetGenericTypeDefinition() == genericDefinition;
    }
}
