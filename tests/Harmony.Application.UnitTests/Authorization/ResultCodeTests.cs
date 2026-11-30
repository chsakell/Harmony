using Harmony.Shared.Wrapper;
using Shouldly;
using Xunit;

namespace Harmony.Application.UnitTests.Authorization
{
    /// <summary>
    /// The client and the server share <see cref="ResultCode"/> and send it as a number, so the refusal codes are
    /// appended and the existing codes keep their numbers.
    /// </summary>
    public class ResultCodeTests
    {
        [Fact]
        [Trait("Requirement", "NFR-205")]
        public void ResultCode_RefusalCodes_AppendedKeepingExistingNumbers()
        {
            ((int)ResultCode.Ok).ShouldBe(0);
            ((int)ResultCode.UnauthorisedAccess).ShouldBe(1);
            ((int)ResultCode.InactiveWorkspace).ShouldBe(2);
            ((int)ResultCode.NotFound).ShouldBe(3);
            ((int)ResultCode.Conflict).ShouldBe(4);
        }
    }
}
