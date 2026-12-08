using Harmony.Application.Helpers;
using Shouldly;
using Xunit;

namespace Harmony.Application.UnitTests.Helpers
{
    /// <summary>
    /// Card key extraction from free text (commit messages, branch names), for example <c>HAR-42</c>.
    /// Allowed neighbours on both sides of a key: start or end of text, space, <c>_</c>, <c>-</c>, <c>/</c>,
    /// <c>.</c> and <c>,</c> (#7).
    /// </summary>
    public class CardHelperGetSerialKeyTests
    {
        [Theory]
        [Trait("Requirement", "FR-006")]
        [InlineData("HAR-42 fix login", "HAR-42")]
        [InlineData("feature/HAR-42_login", "HAR-42")]
        [InlineData("fixes abc-7 and HAR-9", "abc-7")]
        public void GetSerialKey_KeyWithAllowedNeighbours_ReturnsFirstKey(string text, string expected)
        {
            CardHelper.GetSerialKey(text).ShouldBe(expected);
        }

        [Theory]
        [Trait("Requirement", "FR-007")]
        [InlineData("no key here")]
        [InlineData("#HAR-42")]
        [InlineData("see HARMONY-12")]
        [InlineData("HAR-42x")]
        [InlineData("AB-1")]
        public void GetSerialKey_NoKeyWithAllowedNeighbours_ReturnsNull(string text)
        {
            CardHelper.GetSerialKey(text).ShouldBeNull();
        }

        [Theory]
        [Trait("Requirement", "FR-006")]
        [Trait("Bug", "7")]
        [InlineData("Fixes HAR-42.", "HAR-42")]
        [InlineData("feature/HAR-42.fix", "HAR-42")]
        [InlineData("HAR-1,HAR-2", "HAR-1")]
        [InlineData("release/1.0,HAR-7", "HAR-7")]
        public void GetSerialKey_KeyNextToPeriodOrComma_ReturnsKey(string text, string expected)
        {
            // Formerly pinned as known defect 4f: '.' and ',' are legal in git ref names, so they count as neighbours.
            CardHelper.GetSerialKey(text).ShouldBe(expected);
        }

        [Theory]
        [Trait("Requirement", "FR-006")]
        [Trait("Bug", "7")]
        [InlineData("HAR-1x HAR-1", "HAR-1")]
        [InlineData("feature/HAR-7x-HAR-7", "HAR-7")]
        [InlineData("har-3x/HAR-3", "HAR-3")]
        public void GetSerialKey_RepeatedKeyValidOnlyLater_ReturnsLaterOccurrence(string text, string expected)
        {
            // Each occurrence is checked at its own position, not at the first occurrence of the same text.
            CardHelper.GetSerialKey(text).ShouldBe(expected);
        }

        [Theory]
        [Trait("Requirement", "FR-007")]
        [InlineData("HAR-42: fix login")]
        [InlineData("HAR-1x HAR-1y")]
        public void GetSerialKey_NoOccurrenceWithAllowedNeighbours_ReturnsNull(string text)
        {
            // Guard, passes before the fix: ':' stays outside the allowed neighbours (git ref names cannot contain it),
            // and a repeated key with no valid occurrence still finds nothing.
            CardHelper.GetSerialKey(text).ShouldBeNull();
        }

        [Fact]
        [Trait("Requirement", "FR-007")]
        [Trait("Bug", "7")]
        public void GetSerialKey_NullText_ReturnsNull()
        {
            // Formerly pinned as known defect 4d: no text means no key, not an exception.
            CardHelper.GetSerialKey(null!).ShouldBeNull();
        }

        [Fact]
        [Trait("Requirement", "FR-007")]
        public void GetSerialKey_EmptyText_ReturnsNull()
        {
            CardHelper.GetSerialKey(string.Empty).ShouldBeNull();
        }
    }
}
