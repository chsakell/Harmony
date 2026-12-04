using System.Security.Claims;
using Harmony.Api.IntegrationTests.Harness;
using Harmony.Application.Authorization;
using Harmony.Application.Features.Cards.Commands.CreateCheckListItem;
using Mediator;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace Harmony.Api.IntegrationTests.Dispatch
{
    /// <summary>
    /// The Api's own dispatcher registration, as its startup leaves it (spec #46, FR-421, FR-423, NFR-406): every
    /// Application request has a handler, handlers and the authorization step live for one request scope, and that
    /// step is the only pipeline step.
    /// </summary>
    public class DispatcherRegistrationTests(ApiTestHost host)
    {
        /// <summary>The generated dispatcher class, which is internal to the host.</summary>
        private const string GeneratedMediator = "Mediator.Mediator";

        [Fact]
        [Trait("Requirement", "FR-423")]
        public async Task Api_EveryApplicationRequest_HasHandler()
        {
            var api = await host.GetAsync();
            var requests = typeof(IResourceRequest).Assembly.GetTypes()
                .Where(type => type.IsClass && !type.IsAbstract && !type.IsGenericTypeDefinition && typeof(IBaseRequest).IsAssignableFrom(type))
                .ToList();
            using var scope = api.Services.CreateScope();

            var withoutHandler = requests
                .Where(request => scope.ServiceProvider.GetService(HandlerType(request)) is null)
                .Select(request => request.FullName)
                .Order(StringComparer.Ordinal)
                .ToList();

            requests.ShouldNotBeEmpty();
            withoutHandler.ShouldBeEmpty("The Api has no handler for: " + string.Join(", ", withoutHandler));
        }

        [Fact]
        [Trait("Requirement", "NFR-406")]
        public async Task Api_HandlersMediatorAndBehavior_AreScoped()
        {
            var api = await host.GetAsync();

            var dispatch = api.ServiceDescriptors
                .Where(descriptor => IsHandlerService(descriptor.ServiceType)
                    || IsClosed(descriptor.ServiceType, typeof(IPipelineBehavior<,>))
                    || descriptor.ServiceType == typeof(IMediator)
                    || descriptor.ServiceType == typeof(ISender)
                    || descriptor.ServiceType == typeof(IPublisher)
                    || descriptor.ServiceType.FullName == GeneratedMediator)
                .ToList();

            dispatch.ShouldContain(descriptor => IsClosed(descriptor.ServiceType, typeof(IRequestHandler<,>)));
            dispatch.ShouldContain(descriptor => IsClosed(descriptor.ServiceType, typeof(IPipelineBehavior<,>)));
            dispatch.ShouldContain(descriptor => descriptor.ServiceType == typeof(IMediator));
            dispatch.ShouldContain(descriptor => descriptor.ServiceType.FullName == GeneratedMediator);
            dispatch.Where(descriptor => descriptor.Lifetime != ServiceLifetime.Scoped)
                .Select(descriptor => $"{descriptor.ServiceType}: {descriptor.Lifetime}")
                .Distinct()
                .ShouldBeEmpty();
        }

        [Fact]
        [Trait("Requirement", "NFR-406")]
        public async Task Api_OnlyPipelineStep_IsResourceAuthorization()
        {
            var api = await host.GetAsync();

            var steps = api.ServiceDescriptors
                .Where(descriptor => descriptor.ServiceType.IsGenericType
                    && descriptor.ServiceType.GetGenericTypeDefinition() == typeof(IPipelineBehavior<,>))
                .Select(descriptor => descriptor.ImplementationType is { IsGenericType: true } implementation
                    ? implementation.GetGenericTypeDefinition()
                    : descriptor.ImplementationType)
                .Distinct()
                .ToList();

            steps.ShouldHaveSingleItem().ShouldBe(typeof(ResourceAuthorizationBehavior<,>));
        }

        /// <summary>
        /// One send runs the handler once: the owner's new checklist item is inserted once. The step checks the
        /// request with the owner as the current user, as for an HTTP request.
        /// </summary>
        [Fact]
        [Trait("Requirement", "FR-421")]
        public async Task Api_SendOnce_HandlerRunsOnce()
        {
            var api = await host.GetAsync();
            var fixture = await FixtureFactory.CreateAsync(api.Services, api.Owner);
            var accessor = api.Services.GetRequiredService<IHttpContextAccessor>();
            accessor.HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, api.Owner.Id)], "test")),
            };

            try
            {
                using var scope = api.Services.CreateScope();
                var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
                var command = new CreateCheckListItemCommand(fixture.ChecklistId, "Dispatched once " + Guid.NewGuid(), null, fixture.CardId);

                using var counting = api.Commands.Begin();
                var result = await mediator.Send(command, TestContext.Current.CancellationToken);

                result.Succeeded.ShouldBeTrue(string.Join(", ", result.Messages));
                counting.Commands.Count(text => text.Contains("INSERT INTO \"CheckListItems\"", StringComparison.Ordinal))
                    .ShouldBe(1, string.Join(Environment.NewLine + Environment.NewLine, counting.Commands));
            }
            finally
            {
                accessor.HttpContext = null;
            }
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
