using System.Text.Json;
using Shouldly;
using Xunit;

namespace Harmony.ApiGateway.UnitTests
{
    /// <summary>The Ocelot route files send every Api request through the forwarding handler (spec #44, FR-332).</summary>
    public class OcelotRouteTests
    {
        [Theory]
        [Trait("Requirement", "FR-332")]
        [InlineData("ocelot.json")]
        [InlineData("ocelot.docker.json")]
        public void CoreRoute_ListsForwardedForHandler_InBothFiles(string file)
        {
            var path = Path.Combine(RepositoryRoot(), "src", "ApiGateways", "Harmony.ApiGateway", file);
            using var document = JsonDocument.Parse(File.ReadAllText(path));

            var core = document.RootElement.GetProperty("Routes").EnumerateArray()
                .Where(route => route.GetProperty("UpstreamPathTemplate").GetString()!.StartsWith("/core/", StringComparison.Ordinal))
                .ToList();

            core.ShouldNotBeEmpty();
            foreach (var route in core)
            {
                route.TryGetProperty("DelegatingHandlers", out var handlers).ShouldBeTrue($"{file}: the /core route lists no DelegatingHandlers");
                handlers.EnumerateArray().Select(handler => handler.GetString()).ShouldContain("ForwardedForHandler");
            }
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
