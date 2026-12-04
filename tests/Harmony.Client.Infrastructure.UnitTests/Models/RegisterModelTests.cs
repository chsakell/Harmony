using System.ComponentModel.DataAnnotations;
using Harmony.Client.Infrastructure.Models.Account;
using Harmony.Shared.Constants.User;
using Shouldly;
using Xunit;

namespace Harmony.Client.Infrastructure.UnitTests.Models
{
    /// <summary>The register form's password check before anything is sent (spec #44, FR-345).</summary>
    public class RegisterModelTests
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
            var model = new RegisterModel
            {
                FirstName = "Ada",
                LastName = "Lovelace",
                Email = "ada@example.test",
                UserName = "adalovelace",
                Password = password,
                ConfirmPassword = password,
            };

            var errors = Validate(model);

            if (valid)
            {
                errors.ShouldBeEmpty();
            }
            else
            {
                errors.ShouldHaveSingleItem().ShouldBeOneOf(PasswordPolicy.TooShortMessage, PasswordPolicy.TooLongMessage);
            }
        }

        [Fact]
        [Trait("Requirement", "FR-345")]
        public void ToRequest_CopiesEveryField()
        {
            var model = new RegisterModel
            {
                FirstName = "Ada",
                LastName = "Lovelace",
                Email = "ada@example.test",
                UserName = "adalovelace",
                PhoneNumber = "+30 210 0000000",
                Password = "a-long-enough-password",
                ConfirmPassword = "a-long-enough-password",
            };

            var request = model.ToRequest();

            request.FirstName.ShouldBe(model.FirstName);
            request.LastName.ShouldBe(model.LastName);
            request.Email.ShouldBe(model.Email);
            request.UserName.ShouldBe(model.UserName);
            request.PhoneNumber.ShouldBe(model.PhoneNumber);
            request.Password.ShouldBe(model.Password);
            request.ConfirmPassword.ShouldBe(model.ConfirmPassword);
        }

        internal static List<string?> Validate(object model)
        {
            var results = new List<ValidationResult>();
            Validator.TryValidateObject(model, new ValidationContext(model), results, validateAllProperties: true);
            return results.Select(result => result.ErrorMessage).ToList();
        }
    }
}
