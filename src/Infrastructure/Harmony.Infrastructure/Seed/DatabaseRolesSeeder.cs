using Harmony.Application.Contracts.Persistence;
using Harmony.Infrastructure.Helpers;
using Harmony.Persistence.DbContext;
using Harmony.Persistence.Identity;
using Harmony.Shared.Constants.Permission;
using Harmony.Shared.Constants.Role;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;

namespace Harmony.Infrastructure.Seed
{
    /// <summary>
    /// Creates the Administrator and Basic roles if missing and gives Administrator every registered permission, in
    /// every environment (spec #44, FR-310). Accounts are seeded by <see cref="DemoAccountsSeeder"/> (Development) and
    /// <see cref="InitialAdministratorSeeder"/> (outside Development).
    /// </summary>
    public class DatabaseRolesSeeder : IDatabaseSeeder
    {
        public int Order => 1;

        private readonly ILogger<DatabaseRolesSeeder> _logger;
        private readonly IStringLocalizer<DatabaseRolesSeeder> _localizer;
        private readonly HarmonyContext _db;
        private readonly RoleManager<HarmonyRole> _roleManager;

        public DatabaseRolesSeeder(
            RoleManager<HarmonyRole> roleManager,
            HarmonyContext db,
            ILogger<DatabaseRolesSeeder> logger,
            IStringLocalizer<DatabaseRolesSeeder> localizer)
        {
            _roleManager = roleManager;
            _db = db;
            _logger = logger;
            _localizer = localizer;
        }

        public async Task Initialize()
        {
            _db.Database.EnsureCreated();

            try
            {
                await AddAdministratorRole();
                await AddBasicRole();
                await _db.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex);
            }
        }

        private async Task AddAdministratorRole()
        {
            var adminRoleInDb = await _roleManager.FindByNameAsync(RoleConstants.AdministratorRole);

            if (adminRoleInDb == null)
            {
                await _roleManager.CreateAsync(new HarmonyRole(RoleConstants.AdministratorRole, _localizer["Administrator role with full permissions"]));
                adminRoleInDb = await _roleManager.FindByNameAsync(RoleConstants.AdministratorRole);
                _logger.LogInformation(_localizer["Seeded Administrator Role."]);
            }

            foreach (var permission in Permissions.GetRegisteredPermissions())
            {
                await _roleManager.AddPermissionClaim(adminRoleInDb, permission);
            }
        }

        private async Task AddBasicRole()
        {
            if (await _roleManager.FindByNameAsync(RoleConstants.BasicRole) == null)
            {
                await _roleManager.CreateAsync(new HarmonyRole(RoleConstants.BasicRole, _localizer["Basic role with default permissions"]));
                _logger.LogInformation(_localizer["Seeded Basic Role."]);
            }
        }
    }
}
