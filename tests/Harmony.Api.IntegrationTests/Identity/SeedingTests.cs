using System.Net.Http.Json;
using Harmony.Api.IntegrationTests.Harness;
using Harmony.Application.Responses;
using Harmony.Persistence.Identity;
using Harmony.Shared.Constants.Permission;
using Harmony.Shared.Constants.Role;
using Harmony.Shared.Constants.User;
using Harmony.Shared.Wrapper;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace Harmony.Api.IntegrationTests.Identity
{
    /// <summary>
    /// What the Api seeds at startup, by environment (spec #44, FR-310 to FR-315, FR-317). Each case starts its own
    /// hosts on a new database. An "upgraded install" is a database a Development host seeded with the demo accounts.
    /// </summary>
    [Collection(SeparateHosts.Name)]
    public class SeedingTests(ApiTestHost host)
    {
        internal const string AdminEmail = "admin@harmony.com";
        private const string JohnEmail = "john@harmony.com";
        private const string OwnerEmail = "owner@example.test";
        internal const string OwnerPassword = "a-long-and-unusual-password";

        [Fact]
        [Trait("Requirement", "FR-310")]
        public async Task Start_EmptyDbOutsideDevelopment_RolesAndAllPermissions()
        {
            var api = await host.GetAsync();
            var factory = api.CreateFactory(Environments.Production);

            using var scope = factory.Services.CreateScope();
            var roles = scope.ServiceProvider.GetRequiredService<RoleManager<HarmonyRole>>();
            var administrator = await roles.FindByNameAsync(RoleConstants.AdministratorRole);
            (await roles.FindByNameAsync(RoleConstants.BasicRole)).ShouldNotBeNull();
            var claims = await roles.GetClaimsAsync(administrator.ShouldNotBeNull());

            claims.Where(claim => claim.Type == ApplicationClaimTypes.Permission).Select(claim => claim.Value)
                .ShouldBe(Permissions.GetRegisteredPermissions(), ignoreOrder: true);
        }

        [Fact]
        [Trait("Requirement", "FR-311")]
        public async Task Start_Development_CreatesDemoAccounts()
        {
            var api = await host.GetAsync();
            var factory = api.CreateFactory(Environments.Development);

            (await RolesOfAsync(factory, AdminEmail)).ShouldBe([RoleConstants.AdministratorRole]);
            (await RolesOfAsync(factory, JohnEmail)).ShouldBe([RoleConstants.BasicRole]);
            using var client = factory.CreateApiClient();
            (await SignInSucceedsAsync(client, AdminEmail, UserConstants.DefaultPassword)).ShouldBeTrue();
            (await SignInSucceedsAsync(client, JohnEmail, UserConstants.DefaultPassword)).ShouldBeTrue();
        }

        [Fact]
        [Trait("Requirement", "FR-312")]
        public async Task Start_NoInitialAdministrator_NoAccount()
        {
            var api = await host.GetAsync();
            var factory = api.CreateFactory(Environments.Production);

            (await UsersAsync(factory)).ShouldBeEmpty();
        }

        [Fact]
        [Trait("Requirement", "FR-313")]
        public async Task Start_InitialAdministrator_CreatesOneAdmin_SecondStartCreatesNothing()
        {
            var api = await host.GetAsync();
            var factory = api.CreateFactory(Environments.Production, WithOwner);

            var created = (await UsersAsync(factory)).ShouldHaveSingleItem();
            created.Email.ShouldBe(OwnerEmail);
            created.UserName.ShouldBe(OwnerEmail);
            created.FirstName.ShouldBe("Harmony");
            created.LastName.ShouldBe("Administrator");
            created.PhoneNumber.ShouldBeNull();
            created.IsActive.ShouldBeTrue();
            created.EmailConfirmed.ShouldBeTrue();
            (await RolesOfAsync(factory, OwnerEmail)).ShouldBe([RoleConstants.AdministratorRole]);
            using var client = factory.CreateApiClient();
            (await SignInSucceedsAsync(client, OwnerEmail, OwnerPassword)).ShouldBeTrue();

            var restarted = api.CreateFactory(Environments.Production, WithOwner, databaseName: factory.DatabaseName);

            (await UsersAsync(restarted)).ShouldHaveSingleItem().Id.ShouldBe(created.Id);
        }

        [Fact]
        [Trait("Requirement", "FR-314")]
        public async Task Start_UpgradedAdminHasPublishedPassword_ReplacedRolesUnchanged()
        {
            var api = await host.GetAsync();
            var upgraded = await UpgradedInstallAsync(api);
            var before = await UserAsync(upgraded, AdminEmail);

            var factory = api.CreateFactory(Environments.Production, WithAdminAsInitial, databaseName: upgraded.DatabaseName);

            using var client = factory.CreateApiClient();
            (await SignInSucceedsAsync(client, AdminEmail, OwnerPassword)).ShouldBeTrue();
            (await SignInSucceedsAsync(client, AdminEmail, UserConstants.DefaultPassword)).ShouldBeFalse();
            (await RolesOfAsync(factory, AdminEmail)).ShouldBe([RoleConstants.AdministratorRole]);
            var after = await UserAsync(factory, AdminEmail);
            (after.Id, after.UserName, after.FirstName, after.LastName, after.IsActive, after.EmailConfirmed)
                .ShouldBe((before.Id, before.UserName, before.FirstName, before.LastName, before.IsActive, before.EmailConfirmed));
            factory.Logs.Entries.ShouldNotContain(entry => entry.Message.Contains(OwnerPassword), "no log may hold the password");
        }

        [Fact]
        [Trait("Requirement", "FR-314")]
        public async Task Start_UpgradedAdminHasOtherPassword_Unchanged()
        {
            var api = await host.GetAsync();
            var upgraded = await UpgradedInstallAsync(api);
            const string own = "the-administrators-own-password";
            using (var scope = upgraded.Services.CreateScope())
            {
                var users = scope.ServiceProvider.GetRequiredService<UserManager<HarmonyUser>>();
                var admin = (await users.FindByEmailAsync(AdminEmail)).ShouldNotBeNull();
                (await users.RemovePasswordAsync(admin)).Succeeded.ShouldBeTrue();
                (await users.AddPasswordAsync(admin, own)).Succeeded.ShouldBeTrue();
            }

            var hash = (await UserAsync(upgraded, AdminEmail)).PasswordHash;

            var factory = api.CreateFactory(Environments.Production, WithAdminAsInitial, databaseName: upgraded.DatabaseName);

            (await UserAsync(factory, AdminEmail)).PasswordHash.ShouldBe(hash);
            using var client = factory.CreateApiClient();
            (await SignInSucceedsAsync(client, AdminEmail, own)).ShouldBeTrue();
        }

        [Theory]
        [Trait("Requirement", "FR-315")]
        [InlineData("only email")]
        [InlineData("ten-character password")]
        public async Task Start_HalfSetOrShortPassword_StopsOutsideDevelopment_StartsInDevelopment(string kind)
        {
            var api = await host.GetAsync();
            var password = kind == "only email" ? null : "ten-chars!";
            void Configure(Dictionary<string, string?> settings)
            {
                settings["InitialAdministrator:Email"] = OwnerEmail;
                if (password is not null)
                {
                    settings["InitialAdministrator:Password"] = password;
                }
            }

            var production = api.CreateFactory(Environments.Production, Configure);
            var exception = Should.Throw<Exception>(() => production.Services);
            var development = api.CreateFactory(Environments.Development, Configure);

            Failures(exception).ShouldContain(failure => failure.Contains("InitialAdministrator:Password"));
            production.Logs.Entries.ShouldContain(entry => entry.Level == LogLevel.Critical && entry.Message.Contains("InitialAdministrator:Password"));
            if (password is not null)
            {
                production.Logs.Entries.ShouldNotContain(entry => entry.Message.Contains(password), "no log may hold the password");
            }

            (await api.DatabaseExistsAsync(production.DatabaseName)).ShouldBeFalse("the Api must stop before it migrates");
            development.Services.ShouldNotBeNull("in Development InitialAdministrator is ignored");
            (await UsersAsync(development)).ShouldNotContain(user => user.Email == OwnerEmail);
        }

        [Fact]
        [Trait("Requirement", "FR-317")]
        public async Task Start_JohnHasPublishedPassword_OneWarningForJohnOnly()
        {
            var api = await host.GetAsync();
            var upgraded = await UpgradedInstallAsync(api);
            var adminId = (await UserAsync(upgraded, AdminEmail)).Id;
            var johnId = (await UserAsync(upgraded, JohnEmail)).Id;

            var factory = api.CreateFactory(Environments.Production, WithAdminAsInitial, databaseName: upgraded.DatabaseName);
            _ = factory.Services;

            // The FR-317 warnings: a demo account that still has the published password. The FR-314 replacement of the
            // administrator's password is a different Warning (NFR-308).
            var stillPublished = factory.Logs.Entries
                .Where(entry => entry.Level == LogLevel.Warning && entry.Message.Contains("still has the published password"))
                .ToList();
            stillPublished.ShouldHaveSingleItem().Message.ShouldContain(johnId);
            stillPublished.ShouldNotContain(entry => entry.Message.Contains(adminId));
        }

        private static void WithOwner(Dictionary<string, string?> settings)
        {
            settings["InitialAdministrator:Email"] = OwnerEmail;
            settings["InitialAdministrator:Password"] = OwnerPassword;
        }

        internal static void WithAdminAsInitial(Dictionary<string, string?> settings)
        {
            settings["InitialAdministrator:Email"] = AdminEmail;
            settings["InitialAdministrator:Password"] = OwnerPassword;
        }

        /// <summary>A database with the demo accounts and the published password, as an install before #44 has.</summary>
        internal static async Task<HarmonyApiFactory> UpgradedInstallAsync(ApiTestHost api)
        {
            var development = api.CreateFactory(Environments.Development);
            (await UsersAsync(development)).Count.ShouldBe(2);
            return development;
        }

        private static async Task<List<HarmonyUser>> UsersAsync(HarmonyApiFactory factory)
        {
            using var scope = factory.Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<UserManager<HarmonyUser>>().Users.AsNoTracking()
                .ToListAsync(TestContext.Current.CancellationToken);
        }

        internal static async Task<HarmonyUser> UserAsync(HarmonyApiFactory factory, string email)
        {
            using var scope = factory.Services.CreateScope();
            return (await scope.ServiceProvider.GetRequiredService<UserManager<HarmonyUser>>().FindByEmailAsync(email)).ShouldNotBeNull();
        }

        private static async Task<IList<string>> RolesOfAsync(HarmonyApiFactory factory, string email)
        {
            using var scope = factory.Services.CreateScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<HarmonyUser>>();
            return await users.GetRolesAsync((await users.FindByEmailAsync(email)).ShouldNotBeNull());
        }

        private static async Task<bool> SignInSucceedsAsync(HttpClient client, string email, string password)
        {
            using var response = await client.PostSignInAsync(email, password);
            var result = await response.Content.ReadFromJsonAsync<Result<TokenResponse>>(TestContext.Current.CancellationToken);
            return result.ShouldNotBeNull().Succeeded;
        }

        private static IReadOnlyList<string> Failures(Exception exception)
        {
            for (var current = exception; current is not null; current = current.InnerException)
            {
                if (current is OptionsValidationException validation)
                {
                    return [.. validation.Failures];
                }
            }

            throw new ShouldAssertException($"The host stopped with {exception.GetType().Name}, not an OptionsValidationException: {exception.Message}");
        }
    }
}
