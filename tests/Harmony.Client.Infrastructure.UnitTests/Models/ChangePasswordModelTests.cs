using Harmony.Client.Infrastructure.Models.Account;
using Harmony.Shared.Constants.User;
using Shouldly;
using Xunit;

namespace Harmony.Client.Infrastructure.UnitTests.Models
{
    /// <summary>The change-password form's check of the new password before anything is sent (spec #44, FR-345).</summary>
    public class ChangePasswordModelTests
    {
        [Theory]
        [Trait("Requirement", "FR-345")]
        [InlineData(11, false)]
        [InlineData(12, true)]
        [InlineData(128, true)]
        [InlineData(129, false)]
        public void Password11Chars_Invalid_12Valid_129Invalid(int length, bool valid)
        {
            var password = new string('a', length);
            var model = new ChangePasswordModel
            {
                CurrentPassword = "the-current-one",
                NewPassword = password,
                ConfirmPassword = password,
            };

            var errors = RegisterModelTests.Validate(model);

            if (valid)
            {
                errors.ShouldBeEmpty();
            }
            else
            {
                errors.ShouldHaveSingleItem().ShouldBeOneOf(PasswordPolicy.TooShortMessage, PasswordPolicy.TooLongMessage);
            }
        }
    }
}
