using Harmony.Persistence.Identity;
using Harmony.Shared.Constants.User;
using Microsoft.AspNetCore.Identity;

namespace Harmony.Infrastructure.Services.Identity
{
    /// <summary>
    /// Applies <see cref="PasswordPolicy"/> wherever Identity sets a password: registration, change and reset (spec #44,
    /// FR-337, FR-338, FR-357). Each broken rule is one error whose description is the policy's message. Sign-in does not
    /// run validators, so existing passwords keep working (FR-339).
    /// </summary>
    public sealed class HarmonyPasswordValidator : IPasswordValidator<HarmonyUser>
    {
        public Task<IdentityResult> ValidateAsync(UserManager<HarmonyUser> manager, HarmonyUser user, string? password)
        {
            var messages = PasswordPolicy.Check(password ?? string.Empty, user.Email, user.UserName);
            var result = messages.Count == 0
                ? IdentityResult.Success
                : IdentityResult.Failed(messages.Select(message => new IdentityError { Code = nameof(PasswordPolicy), Description = message }).ToArray());
            return Task.FromResult(result);
        }
    }
}
