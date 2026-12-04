using Harmony.Application.Authorization;
using Mediator;
using Shouldly;
using Xunit;

namespace Harmony.Application.UnitTests.Dispatch
{
    /// <summary>
    /// The Api's dispatcher scans only the Application assembly, so every request type declared there needs its handler
    /// there too (spec #46, FR-423). A request handled by another service belongs in that service's own project, as the
    /// automation requests are in <c>Harmony.Application.Automations</c> (Flagged concern 8).
    /// </summary>
    public class RequestHandlerPlacementTests
    {
        [Fact]
        [Trait("Requirement", "FR-423")]
        public void ApplicationRequests_EachHasHandlerInApplication()
        {
            var types = typeof(IResourceRequest).Assembly.GetTypes();

            var handled = types
                .Where(type => type.IsClass && !type.IsAbstract)
                .SelectMany(type => type.GetInterfaces())
                .Where(contract => contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(IRequestHandler<,>))
                .Select(contract => contract.GetGenericArguments()[0])
                .ToHashSet();

            var withoutHandler = types
                .Where(type => type.IsClass && !type.IsAbstract && !type.IsGenericTypeDefinition && typeof(IBaseRequest).IsAssignableFrom(type))
                .Where(type => !handled.Contains(type))
                .Select(type => type.FullName)
                .Order(StringComparer.Ordinal)
                .ToList();

            withoutHandler.ShouldBeEmpty("These request types are declared in Application but handled elsewhere, so the Api's "
                + "dispatcher would have no handler for them: " + string.Join(", ", withoutHandler));
        }
    }
}
