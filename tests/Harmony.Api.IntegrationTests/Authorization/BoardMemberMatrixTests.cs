using Harmony.Api.IntegrationTests.Harness;
using Xunit;

namespace Harmony.Api.IntegrationTests.Authorization
{
    /// <summary>
    /// The Board Member rule (spec #27, <i>Matrix rules</i>): on a Private board, a board Member is let in on every
    /// <c>change</c> line and forbidden (403) on every <c>board-admin</c> line, which changes nothing (FR-214, FR-223).
    /// One class per rule, so that xUnit runs the rules in parallel (NFR-204).
    /// </summary>
    public class BoardMemberMatrixTests(ApiTestHost host)
    {
        [Theory]
        [Trait("Requirement", "FR-223")]
        [Trait("Requirement", "FR-214")]
        [Trait("Requirement", "NFR-201")]
        [MemberData(nameof(MatrixRows.BoardMemberRows), MemberType = typeof(MatrixRows))]
        public Task BoardMemberRequest_ChangeLetInBoardAdminForbidden(string method, string route) =>
            RoleRuleRunner.RunAsync(host, Rule.BoardMember, method, route);
    }
}
