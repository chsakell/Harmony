using Harmony.Application.Configurations;
using Harmony.Shared.Constants.User;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Harmony.Infrastructure.Services.Identity.Options
{
    /// <summary>
    /// Checks <see cref="InitialAdministratorConfiguration"/> outside Development (spec #44, FR-315): both values or
    /// neither, and a password that meets <see cref="PasswordPolicy"/> with the email as email and username. In
    /// Development the section is ignored. No failure contains the password.
    /// </summary>
    public sealed class InitialAdministratorValidator(IHostEnvironment environment) : IValidateOptions<InitialAdministratorConfiguration>
    {
        private const string Section = InitialAdministratorConfiguration.SectionName;

        public ValidateOptionsResult Validate(string? name, InitialAdministratorConfiguration options)
        {
            if (environment.IsDevelopment())
            {
                return ValidateOptionsResult.Success;
            }

            var hasEmail = !string.IsNullOrEmpty(options.Email);
            var hasPassword = !string.IsNullOrEmpty(options.Password);

            if (hasEmail != hasPassword)
            {
                var missing = hasEmail ? nameof(options.Password) : nameof(options.Email);
                return ValidateOptionsResult.Fail(
                    $"{Section}:{nameof(options.Email)} and {Section}:{nameof(options.Password)} must be set together: " +
                    $"{Section}:{missing} is missing.");
            }

            if (!hasPassword)
            {
                return ValidateOptionsResult.Success;
            }

            var broken = PasswordPolicy.Check(options.Password, options.Email, options.Email);
            return broken.Count == 0
                ? ValidateOptionsResult.Success
                : ValidateOptionsResult.Fail($"{Section}:{nameof(options.Password)} breaks the password policy: {string.Join(" ", broken)}");
        }
    }
}
