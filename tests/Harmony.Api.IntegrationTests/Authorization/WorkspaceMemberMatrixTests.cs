using Harmony.Api.IntegrationTests.Harness;
using Xunit;

namespace Harmony.Api.IntegrationTests.Authorization
{
    /// <summary>
    /// The workspace member rule (spec #27, <i>Matrix rules</i>): a workspace member who is not its creator, and not on
    /// the Private fixture board, is let in on every <c>workspace-member</c> line (FR-212) and forbidden (403) on every
    /// <c>workspace-creator</c> line, which changes nothing (FR-214, FR-230).
    /// </summary>
    public class WorkspaceMemberMatrixTests(ApiTestHost host)
    {
        [Theory]
        [Trait("Requirement", "FR-212")]
        [Trait("Requirement", "FR-230")]
        [Trait("Requirement", "FR-214")]
        [Trait("Requirement", "NFR-201")]
        [MemberData(nameof(MatrixRows.WorkspaceMemberRows), MemberType = typeof(MatrixRows))]
        public Task WorkspaceMemberRequest_MemberLetInCreatorForbidden(string method, string route) =>
            RoleRuleRunner.RunAsync(host, Rule.WorkspaceMember, method, route);
    }
}
