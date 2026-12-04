using Harmony.Application.Contracts.Repositories;
using Harmony.Application.Contracts.Services;
using Harmony.Application.Features.Automations.Commands.CreateAutomation;
using Harmony.Application.Features.Automations.Queries.GetAutomationTemplates;
using Harmony.Automations.Extensions;
using Harmony.Domain.Automation;
using Mediator;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Shouldly;
using Xunit;

namespace Harmony.Automations.UnitTests.Dispatch
{
    /// <summary>
    /// The Automations service's own dispatcher registration (<c>AddAutomationApplicationLayer</c>), built with startup
    /// validation as in Development, with a substituted repository and cache (spec #46, FR-421, FR-423, NFR-406). It
    /// covers the 5 automation requests, which live in Harmony.Application.Automations, and none of Application's.
    /// </summary>
    public sealed class AutomationsDispatchTests : IDisposable
    {
        /// <summary>The generated dispatcher class, which is internal to the host.</summary>
        private const string GeneratedMediator = "Mediator.Mediator";

        private readonly IAutomationRepository repository = Substitute.For<IAutomationRepository>();
        private readonly ICacheService cache = Substitute.For<ICacheService>();
        private readonly ServiceCollection services = new();
        private readonly ServiceProvider provider;

        public AutomationsDispatchTests()
        {
            services.AddAutomationApplicationLayer();
            services.AddSingleton(repository);
            services.AddSingleton(cache);

            provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        }

        public void Dispose() => provider.Dispose();

        [Fact]
        [Trait("Requirement", "FR-421")]
        public async Task Send_GetAutomationTemplates_HandlerRunsOnce()
        {
            var template = new AutomationTemplate { Id = "template-id", Name = "Template name" };
            repository.GetTemplates().Returns([template]);
            cache.GetOrCreateAsync(Arg.Any<string>(), Arg.Any<Func<Task<List<AutomationTemplate>>>>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>())
                .Returns(async call => (List<AutomationTemplate>?)await call.Arg<Func<Task<List<AutomationTemplate>>>>()());
            using var scope = provider.CreateScope();

            var result = await scope.ServiceProvider.GetRequiredService<ISender>()
                .Send(new GetAutomationTemplatesQuery(), TestContext.Current.CancellationToken);

            result.Data.ShouldHaveSingleItem().Id.ShouldBe("template-id");
            await repository.Received(1).GetTemplates();
        }

        [Fact]
        [Trait("Requirement", "FR-423")]
        public void Host_FiveAutomationRequests_HaveHandlers()
        {
            var requests = typeof(CreateAutomationCommand).Assembly.GetTypes()
                .Where(type => type.IsClass && !type.IsAbstract && !type.IsGenericTypeDefinition && typeof(IBaseRequest).IsAssignableFrom(type))
                .ToList();
            using var scope = provider.CreateScope();

            var withoutHandler = requests
                .Where(request => scope.ServiceProvider.GetService(HandlerType(request)) is null)
                .Select(request => request.FullName)
                .ToList();

            requests.Count.ShouldBe(5);
            withoutHandler.ShouldBeEmpty("No handler is registered for: " + string.Join(", ", withoutHandler));
        }

        [Fact]
        [Trait("Requirement", "NFR-406")]
        public void Host_Handlers_AreScoped()
        {
            var dispatch = services
                .Where(descriptor => IsHandlerService(descriptor.ServiceType)
                    || descriptor.ServiceType == typeof(IMediator) || descriptor.ServiceType == typeof(ISender)
                    || descriptor.ServiceType == typeof(IPublisher) || descriptor.ServiceType.FullName == GeneratedMediator)
                .ToList();

            dispatch.Count(descriptor => IsClosed(descriptor.ServiceType, typeof(IRequestHandler<,>))).ShouldBe(5);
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

        private static bool IsClosed(Type type, Type genericDefinition) =>
            type.IsGenericType && !type.IsGenericTypeDefinition && type.GetGenericTypeDefinition() == genericDefinition;
    }
}
