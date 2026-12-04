using Harmony.Application.Contracts.Persistence;
using Harmony.Persistence.Identity;
using Harmony.Shared.Constants.Role;
using Harmony.Shared.Constants.User;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Harmony.Infrastructure.Seed
{
    /// <summary>
    /// In Development only, creates the two demo accounts with the published password if they are missing (spec #44,
    /// FR-311). The password is hashed directly, so the password policy does not apply to it.
    /// </summary>
    public class DemoAccountsSeeder(
        UserManager<HarmonyUser> userManager,
        IPasswordHasher<HarmonyUser> passwordHasher,
        IHostEnvironment environment,
        ILogger<DemoAccountsSeeder> logger) : IDatabaseSeeder
    {
        /// <summary>The demo accounts, with their roles. Outside Development they may exist only from an install before #44.</summary>
        public static IReadOnlyList<(string Email, string UserName, string FirstName, string LastName, string Role)> Accounts { get; } =
        [
            ("admin@harmony.com", "administrator", "John", "Smith", RoleConstants.AdministratorRole),
            ("john@harmony.com", "johndoe", "John", "Doe", RoleConstants.BasicRole),
        ];

        public int Order => 2;

        public async Task Initialize()
        {
            if (!environment.IsDevelopment())
            {
                return;
            }

            foreach (var account in Accounts)
            {
                if (await userManager.FindByEmailAsync(account.Email) is not null)
                {
                    continue;
                }

                var user = new HarmonyUser
                {
                    FirstName = account.FirstName,
                    LastName = account.LastName,
                    Email = account.Email,
                    UserName = account.UserName,
                    EmailConfirmed = true,
                    PhoneNumberConfirmed = true,
                    DateCreated = DateTime.Now,
                    IsActive = true,
                };
                user.PasswordHash = passwordHasher.HashPassword(user, UserConstants.DefaultPassword);

                var created = await userManager.CreateAsync(user);
                var added = created.Succeeded ? await userManager.AddToRoleAsync(user, account.Role) : created;
                if (added.Succeeded)
                {
                    logger.LogInformation("Seeded the demo account {UserId} in the {Role} role.", user.Id, account.Role);
                }
                else
                {
                    logger.LogError("Could not seed a demo account: {Errors}", string.Join(" ", added.Errors.Select(error => error.Description)));
                }
            }
        }
    }
}
