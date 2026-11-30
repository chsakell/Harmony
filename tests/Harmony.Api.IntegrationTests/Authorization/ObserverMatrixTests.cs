using Harmony.Api.IntegrationTests.Harness;
using Xunit;

namespace Harmony.Api.IntegrationTests.Authorization
{
    /// <summary>
    /// The Observer rule (spec #27, <i>Matrix rules</i>): on a Private board, a board Observer is let in on every
    /// <c>read</c> line (FR-222) and forbidden (403) on every <c>change</c> and <c>board-admin</c> line, which changes
    /// nothing (FR-214, FR-220, FR-223). One class per rule, so that xUnit runs the rules in parallel (NFR-204).
    /// </summary>
    public class ObserverMatrixTests(ApiTestHost host)
    {
        [Theory]
        [Trait("Requirement", "FR-220")]
        [Trait("Requirement", "FR-222")]
        [Trait("Requirement", "FR-223")]
        [Trait("Requirement", "FR-214")]
        [Trait("Requirement", "NFR-201")]
        [MemberData(nameof(MatrixRows.ObserverRows), MemberType = typeof(MatrixRows))]
        public Task ObserverRequest_ReadLetInOthersForbidden(string method, string route) =>
            RoleRuleRunner.RunAsync(host, Rule.Observer, method, route);
    }
}
