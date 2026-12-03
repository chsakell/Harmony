using Xunit;

namespace Harmony.Api.IntegrationTests.Harness
{
    /// <summary>
    /// Test classes that start their own Api host with <see cref="ApiTestHost.CreateFactory"/> (spec #44). They run
    /// one at a time, so two hosts are never built at the same moment: the minimal-hosting factory finds the host
    /// through a process-wide diagnostic event. They still run in parallel with the classes that share the run's host.
    /// </summary>
    [CollectionDefinition(Name)]
    public sealed class SeparateHosts
    {
        public const string Name = "Separate hosts";
    }
}
