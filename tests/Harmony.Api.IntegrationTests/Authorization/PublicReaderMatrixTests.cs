using Harmony.Api.IntegrationTests.Harness;
using Xunit;

namespace Harmony.Api.IntegrationTests.Authorization
{
    /// <summary>
    /// The public reader rule (spec #27, <i>Matrix rules</i>): on a Public board, a logged-in user with no membership is
    /// let in on every <c>read</c> line (FR-204) and forbidden (403) on every <c>change</c> and <c>board-admin</c> line,
    /// which changes nothing (FR-214, FR-221, FR-223).
    /// </summary>
    public class PublicReaderMatrixTests(ApiTestHost host)
    {
        [Theory]
        [Trait("Requirement", "FR-204")]
        [Trait("Requirement", "FR-221")]
        [Trait("Requirement", "FR-223")]
        [Trait("Requirement", "FR-214")]
        [Trait("Requirement", "NFR-201")]
        [MemberData(nameof(MatrixRows.PublicReaderRows), MemberType = typeof(MatrixRows))]
        public Task PublicReaderRequest_ReadLetInOthersForbidden(string method, string route) =>
            RoleRuleRunner.RunAsync(host, Rule.PublicReader, method, route);
    }
}
