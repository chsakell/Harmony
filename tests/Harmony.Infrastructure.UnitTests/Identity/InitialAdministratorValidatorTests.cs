using Harmony.Application.Configurations;
using Harmony.Infrastructure.Services.Identity.Options;
using Harmony.Shared.Constants.User;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NSubstitute;
using Shouldly;
using Xunit;

namespace Harmony.Infrastructure.UnitTests.Identity
{
    /// <summary>
    /// <c>InitialAdministrator</c> outside Development: both values or neither, and a password that meets the policy
    /// (spec #44, FR-315). In Development it is ignored. No failure contains the password.
    /// </summary>
    [Trait("Requirement", "FR-315")]
    public class InitialAdministratorValidatorTests
    {
        private const string Email = "owner@example.test";
        private const string Password = "a-long-and-unusual-password";

        [Theory]
        [InlineData(null, null)]
        [InlineData("", "")]
        [InlineData(Email, Password)]
        public void Validate_BothOrNeither_Succeeds(string? email, string? password)
        {
            Validate(Environments.Production, email, password).Succeeded.ShouldBeTrue();
        }

        [Theory]
        [InlineData(Email, null, "InitialAdministrator:Password")]
        [InlineData(null, Password, "InitialAdministrator:Email")]
        public void Validate_OnlyOneSet_FailsNamingTheMissingSetting(string? email, string? password, string missing)
        {
            var result = Validate(Environments.Production, email, password);

            result.Failed.ShouldBeTrue();
            result.FailureMessage.ShouldContain(missing);
            if (password is not null)
            {
                result.FailureMessage.ShouldNotContain(password);
            }
        }

        [Theory]
        [InlineData("ten-chars!", "12")]
        [InlineData(UserConstants.DefaultPassword, "published")]
        [InlineData("OWNER@EXAMPLE.TEST", "email or username")]
        public void Validate_PasswordBreaksPolicy_FailsNamingSettingAndRule(string password, string rule)
        {
            var result = Validate(Environments.Production, Email, password);

            result.Failed.ShouldBeTrue();
            result.FailureMessage.ShouldContain("InitialAdministrator:Password");
            result.FailureMessage.ShouldContain(rule);
            result.FailureMessage.ShouldNotContain(password);
        }

        [Theory]
        [InlineData(Email, null)]
        [InlineData(Email, "ten-chars!")]
        public void Validate_Development_IgnoresTheSection(string? email, string? password)
        {
            Validate(Environments.Development, email, password).Succeeded.ShouldBeTrue();
        }

        private static ValidateOptionsResult Validate(string environment, string? email, string? password)
        {
            var hostEnvironment = Substitute.For<IHostEnvironment>();
            hostEnvironment.EnvironmentName.Returns(environment);
            return new InitialAdministratorValidator(hostEnvironment)
                .Validate(null, new InitialAdministratorConfiguration { Email = email, Password = password });
        }
    }
}
