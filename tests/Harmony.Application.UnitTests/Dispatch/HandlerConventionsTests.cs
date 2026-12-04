using System.Reflection;
using Harmony.Application.Authorization;
using Harmony.Application.Features.SourceControl.Commands.CreateBranch;
using Mediator;
using Shouldly;
using Xunit;

namespace Harmony.Application.UnitTests.Dispatch
{
    /// <summary>
    /// Handlers live for one request scope (spec #46, NFR-406), so one handler instance can serve several sends in the
    /// same scope: for example <c>CreatePushCommandHandler</c> sends <c>GetOrCreateRepositoryCommand</c> twice. A handler
    /// must therefore keep no state between sends.
    /// </summary>
    public class HandlerConventionsTests
    {
        [Fact]
        [Trait("Requirement", "NFR-406")]
        public void Handlers_HaveNoMutableInstanceFields()
        {
            var handlers = new[] { typeof(IResourceRequest).Assembly, typeof(CreateBranchCommand).Assembly }
                .SelectMany(assembly => assembly.GetTypes())
                .Where(type => type.IsClass && !type.IsAbstract && type.GetInterfaces().Any(IsRequestHandler))
                .ToList();

            var mutable = handlers
                .SelectMany(handler => InstanceFields(handler).Where(field => !field.IsInitOnly)
                    .Select(field => $"{handler.FullName}.{field.Name}"))
                .Order(StringComparer.Ordinal)
                .ToList();

            handlers.ShouldNotBeEmpty("the filter must find the handlers of Application and Application.SourceControl");
            mutable.ShouldBeEmpty("Make these handler fields readonly, or move the state into the request: " + string.Join(", ", mutable));
        }

        private static bool IsRequestHandler(Type contract) =>
            contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(IRequestHandler<,>);

        /// <summary>The instance fields of <paramref name="type"/> and its base classes.</summary>
        private static IEnumerable<FieldInfo> InstanceFields(Type type)
        {
            for (var current = type; current is not null && current != typeof(object); current = current.BaseType)
            {
                foreach (var field in current.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    yield return field;
                }
            }
        }
    }
}
