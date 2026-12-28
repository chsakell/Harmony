using Harmony.Application.Authorization;
using Harmony.Application.Features.Automations.Commands.CreateAutomation;
using Mediator;
using Shouldly;
using Xunit;

namespace Harmony.Application.UnitTests.Dispatch
{
    /// <summary>
    /// The fail-closed declaration check (#27, NFR-201) sees the same request types through Mediator's request
    /// interface as it saw through MediatR's on develop (spec #46, FR-431). The list was written from develop before
    /// US2 (plan, T12).
    /// </summary>
    public class RequestInventoryTests
    {
        [Fact]
        [Trait("Requirement", "FR-431")]
        [Trait("Requirement", "FR-624")]
        public void RequestTypes_ThroughMediatorInterface_MatchDevelopList()
        {
            var expected = File.ReadAllLines(Path.Combine(RepositoryRoot(), "docs", "features", "46-replace-automapper", "request-types-develop.txt"))
                .Where(line => line.Length > 0)
                .ToList();

            // The same filter as RequestDeclarationTests.EveryRequestType_DeclaresAccessOrIsListed, over the same assemblies.
            var found = new[] { typeof(IResourceRequest).Assembly, typeof(CreateAutomationCommand).Assembly }
                .SelectMany(assembly => assembly.GetTypes())
                .Where(type => type.IsClass && !type.IsAbstract && !type.IsGenericTypeDefinition && typeof(IBaseRequest).IsAssignableFrom(type))
                .Select(type => type.FullName!)
                .Order(StringComparer.Ordinal)
                .ToList();

            expected.Count.ShouldBe(96, "the list written in T12 has 95 names; spec #56 added DeleteSprintCommand (FR-624)");
            found.ShouldBe(expected);
        }

        private static string RepositoryRoot()
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Harmony.slnx")))
            {
                directory = directory.Parent;
            }

            return directory?.FullName ?? throw new InvalidOperationException("Harmony.slnx not found above " + AppContext.BaseDirectory);
        }
    }
}
