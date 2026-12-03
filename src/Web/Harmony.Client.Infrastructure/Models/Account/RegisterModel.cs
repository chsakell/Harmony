using System.ComponentModel.DataAnnotations;
using Harmony.Application.Requests.Identity;
using Harmony.Shared.Constants.User;

namespace Harmony.Client.Infrastructure.Models.Account
{
    /// <summary>
    /// The register form. It checks the password length before anything is sent (spec #44, FR-345); the Api's
    /// <see cref="RegisterRequest"/> has no length rule, so the Api's policy answers with a reason instead of a 400.
    /// </summary>
    public class RegisterModel
    {
        [Required]
        public string FirstName { get; set; }

        [Required]
        public string LastName { get; set; }

        [Required]
        [EmailAddress]
        public string Email { get; set; }

        [Required]
        [MinLength(6)]
        public string UserName { get; set; }

        [Required]
        [MinLength(PasswordPolicy.MinimumLength, ErrorMessage = PasswordPolicy.TooShortMessage)]
        [MaxLength(PasswordPolicy.MaximumLength, ErrorMessage = PasswordPolicy.TooLongMessage)]
        public string Password { get; set; }

        [Required]
        [Compare(nameof(Password))]
        public string ConfirmPassword { get; set; }

        public string PhoneNumber { get; set; }

        public RegisterRequest ToRequest() => new()
        {
            FirstName = FirstName,
            LastName = LastName,
            Email = Email,
            UserName = UserName,
            Password = Password,
            ConfirmPassword = ConfirmPassword,
            PhoneNumber = PhoneNumber,
        };
    }
}
