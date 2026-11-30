using Harmony.Api.IntegrationTests.Harness;
using Xunit;

namespace Harmony.Api.IntegrationTests.Authorization
{
    /// <summary>
    /// The workspace insider rule (spec #27, <i>Matrix rules</i>): on a Workspace board, a workspace member without a
    /// board role is let in on every <c>read</c> and <c>change</c> line (FR-205) and forbidden (403) on every
    /// <c>board-admin</c> line, which changes nothing (FR-214, FR-223).
    /// </summary>
    public class WorkspaceInsiderMatrixTests(ApiTestHost host)
    {
        [Theory]
        [Trait("Requirement", "FR-205")]
        [Trait("Requirement", "FR-223")]
        [Trait("Requirement", "FR-214")]
        [Trait("Requirement", "NFR-201")]
        [MemberData(nameof(MatrixRows.WorkspaceInsiderRows), MemberType = typeof(MatrixRows))]
        public Task WorkspaceInsiderRequest_ReadAndChangeLetInBoardAdminForbidden(string method, string route) =>
            RoleRuleRunner.RunAsync(host, Rule.WorkspaceInsider, method, route);
    }
}
