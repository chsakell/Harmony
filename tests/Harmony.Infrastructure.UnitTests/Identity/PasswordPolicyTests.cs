using Harmony.Shared.Constants.User;
using Shouldly;
using Xunit;

namespace Harmony.Infrastructure.UnitTests.Identity
{
    /// <summary>
    /// The one password policy of the Api, the initial administrator and the client forms (spec #44, FR-337, FR-338,
    /// FR-357): 12 to 128 characters, not the published password, not the account's email or username.
    /// </summary>
    public class PasswordPolicyTests
    {
        private const string Email = "ada@example.test";
        private const string UserName = "ada.lovelace";

        [Theory]
        [Trait("Requirement", "FR-337")]
        [InlineData(11, false)]
        [InlineData(12, true)]
        [InlineData(128, true)]
        [InlineData(129, false)]
        public void Check_Length_AllowsTwelveToOneHundredTwentyEight(int length, bool valid)
        {
            var messages = PasswordPolicy.Check(new string('a', length), Email, UserName);

            (messages.Count == 0).ShouldBe(valid, string.Join("; ", messages));
        }

        [Fact]
        [Trait("Requirement", "FR-337")]
        public void Check_TooShort_MessageNamesTwelve()
        {
            PasswordPolicy.Check("short", Email, UserName).ShouldHaveSingleItem().ShouldContain("12");
        }

        [Fact]
        [Trait("Requirement", "FR-337")]
        public void Check_LowercaseOnly_HasNoCharacterClassRule()
        {
            PasswordPolicy.Check("onlylowercaseletters", Email, UserName).ShouldBeEmpty();
        }

        [Fact]
        [Trait("Requirement", "FR-338")]
        public void Check_PublishedPassword_RefusedSayingPublished()
        {
            var messages = PasswordPolicy.Check(UserConstants.DefaultPassword, Email, UserName);

            messages.ShouldContain(message => message.Contains("published"));
        }

        [Theory]
        [Trait("Requirement", "FR-357")]
        [InlineData("ADA@EXAMPLE.TEST")]
        [InlineData("Ada.Lovelace")]
        public void Check_EmailOrUserNameIgnoringCase_RefusedSayingWhy(string password)
        {
            var messages = PasswordPolicy.Check(password, Email, UserName);

            messages.ShouldContain(message => message.Contains("email or username"));
        }

        [Fact]
        [Trait("Requirement", "FR-337")]
        public void Check_NoAccountYet_ChecksLengthAndPublishedOnly()
        {
            PasswordPolicy.Check("a-long-enough-password", null, null).ShouldBeEmpty();
        }

        [Fact]
        [Trait("Requirement", "FR-337")]
        public void Check_Messages_NeverContainThePassword()
        {
            var password = "ada@example.test";

            PasswordPolicy.Check(password, Email, UserName).ShouldAllBe(message => !message.Contains(password));
        }
    }
}
