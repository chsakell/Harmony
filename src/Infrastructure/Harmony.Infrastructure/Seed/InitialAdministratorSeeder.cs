using Harmony.Application.Configurations;
using Harmony.Application.Contracts.Persistence;
using Harmony.Persistence.Identity;
using Harmony.Shared.Constants.Role;
using Harmony.Shared.Constants.User;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Harmony.Infrastructure.Seed
{
    /// <summary>
    /// Outside Development (spec #44): creates the account named by <c>InitialAdministrator</c> if no account has
    /// that email (FR-313), replaces the published password of that account if it still has it (FR-314), and warns
    /// about each demo account that still has the published password (FR-317). The settings were checked at startup
    /// (FR-315). Logs name user IDs, never emails or passwords (NFR-303, NFR-308).
    /// </summary>
    public class InitialAdministratorSeeder(
        UserManager<HarmonyUser> userManager,
        IPasswordHasher<HarmonyUser> passwordHasher,
        IOptions<InitialAdministratorConfiguration> options,
        IHostEnvironment environment,
        ILogger<InitialAdministratorSeeder> logger) : IDatabaseSeeder
    {
        public int Order => 2;

        public async Task Initialize()
        {
            if (environment.IsDevelopment())
            {
                return;
            }

            var settings = options.Value;
            if (!string.IsNullOrEmpty(settings.Email) && !string.IsNullOrEmpty(settings.Password))
            {
                var existing = await userManager.FindByEmailAsync(settings.Email);
                if (existing is null)
                {
                    await CreateAsync(settings.Email, settings.Password);
                }
                else if (HasPublishedPassword(existing))
                {
                    await ReplacePublishedPasswordAsync(existing, settings.Password);
                }
            }

            foreach (var account in DemoAccountsSeeder.Accounts)
            {
                var demo = await userManager.FindByEmailAsync(account.Email);
                if (demo is not null && HasPublishedPassword(demo))
                {
                    logger.LogWarning(
                        "The demo account {UserId} still has the published password. Set {Setting} to its email, or remove the account.",
                        demo.Id, $"{InitialAdministratorConfiguration.SectionName}:{nameof(InitialAdministratorConfiguration.Email)}");
                }
            }
        }

        private async Task CreateAsync(string email, string password)
        {
            var user = new HarmonyUser
            {
                Email = email,
                UserName = email,
                FirstName = "Harmony",
                LastName = "Administrator",
                PhoneNumber = null,
                IsActive = true,
                EmailConfirmed = true,
                DateCreated = DateTime.Now,
            };

            var created = await userManager.CreateAsync(user, password);
            var added = created.Succeeded ? await userManager.AddToRoleAsync(user, RoleConstants.AdministratorRole) : created;
            if (!added.Succeeded)
            {
                throw new InvalidOperationException("Could not create the initial administrator: "
                    + string.Join(" ", added.Errors.Select(error => error.Description)));
            }

            logger.LogInformation("Created the initial administrator {UserId}.", user.Id);
        }

        private async Task ReplacePublishedPasswordAsync(HarmonyUser user, string password)
        {
            user.PasswordHash = passwordHasher.HashPassword(user, password);
            var updated = await userManager.UpdateAsync(user);
            if (!updated.Succeeded)
            {
                throw new InvalidOperationException("Could not replace the published password of the initial administrator: "
                    + string.Join(" ", updated.Errors.Select(error => error.Description)));
            }

            logger.LogWarning("Replaced the published password of {UserId} with {Setting}.",
                user.Id, $"{InitialAdministratorConfiguration.SectionName}:{nameof(InitialAdministratorConfiguration.Password)}");
        }

        private bool HasPublishedPassword(HarmonyUser user) =>
            user.PasswordHash is not null
            && passwordHasher.VerifyHashedPassword(user, user.PasswordHash, UserConstants.DefaultPassword) != PasswordVerificationResult.Failed;
    }
}
