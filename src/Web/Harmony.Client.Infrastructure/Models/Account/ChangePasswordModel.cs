using System.ComponentModel.DataAnnotations;
using Harmony.Shared.Constants.User;

namespace Harmony.Client.Infrastructure.Models.Account
{
    public class ChangePasswordModel
    {
        [Required]
        public string CurrentPassword { get; set; }

        /// <summary>Checked for length before anything is sent (spec #44, FR-345).</summary>
        [Required]
        [MinLength(PasswordPolicy.MinimumLength, ErrorMessage = PasswordPolicy.TooShortMessage)]
        [MaxLength(PasswordPolicy.MaximumLength, ErrorMessage = PasswordPolicy.TooLongMessage)]
        public string NewPassword { get; set; }

        [Required]
        [Compare(nameof(NewPassword))]
        public string ConfirmPassword { get; set; }
    }
}
