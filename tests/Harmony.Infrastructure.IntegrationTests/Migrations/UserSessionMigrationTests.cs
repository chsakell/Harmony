using Harmony.Infrastructure.IntegrationTests.Harness;
using Harmony.Persistence.DbContext;
using Harmony.Persistence.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Shouldly;
using Xunit;

namespace Harmony.Infrastructure.IntegrationTests.Migrations
{
    /// <summary>
    /// The upgrade to sessions (spec #44): the startup migration adds the session table, keeps every account and
    /// password hash, and clears the stored plain-text renewal tokens (NFR-306, NFR-302), on both providers.
    /// </summary>
    public class UserSessionMigrationTests(DatabaseServers servers)
    {
        private const string MigrationSuffix = "_AddUserSessions";

        [Theory]
        [BothProviders]
        [Trait("Requirement", "NFR-306")]
        [Trait("Requirement", "NFR-302")]
        public async Task Migrate_ExistingUsers_KeepsRowsAndClearsRefreshToken(RelationalProvider provider)
        {
            var database = await TestDatabase.CreateEmptyAsync(servers, provider);
            var cancellation = TestContext.Current.CancellationToken;
            string previous;
            await using (var context = database.CreateContext<HarmonyContext>())
            {
                var migrations = context.Database.GetMigrations().ToList();
                var index = migrations.FindIndex(migration => migration.EndsWith(MigrationSuffix, StringComparison.Ordinal));
                index.ShouldBeGreaterThan(0, $"HarmonyContext needs a {provider} migration named *{MigrationSuffix} after an earlier one");
                previous = migrations[index - 1];
                await context.GetService<IMigrator>().MigrateAsync(previous, cancellation);
            }

            var user = new HarmonyUser
            {
                Id = Guid.NewGuid().ToString(),
                UserName = "upgraded",
                NormalizedUserName = "UPGRADED",
                Email = "upgraded@example.test",
                NormalizedEmail = "UPGRADED@EXAMPLE.TEST",
                FirstName = "Up",
                LastName = "Graded",
                PasswordHash = "AQAAAAIAAYagAAAAEExistingHashThatMustSurvive==",
                SecurityStamp = Guid.NewGuid().ToString(),
                IsActive = true,
                EmailConfirmed = true,
                RefreshToken = "a-plain-text-renewal-token",
                RefreshTokenExpiryTime = new DateTime(2026, 12, 10, 0, 0, 0, DateTimeKind.Unspecified),
                DateCreated = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Unspecified),
            };
            await using (var context = database.CreateContext<HarmonyContext>())
            {
                // Plain SQL, because today's model already has the session table that the old schema lacks. The
                // table and column names are constants; the values are parameters, in the order of ColumnNames.
                object[] values =
                [
                    user.Id, user.UserName, user.NormalizedUserName, user.Email, user.NormalizedEmail, user.FirstName,
                    user.LastName, user.PasswordHash, user.SecurityStamp, user.IsActive, user.EmailConfirmed,
                    user.RefreshToken, user.RefreshTokenExpiryTime, user.DateCreated, false, false, false, 0, false,
                ];
                var placeholders = string.Join(", ", values.Select((_, index) => "{" + index + "}"));
                var insert = "INSERT INTO " + Quote(provider, "identity") + "." + Quote(provider, "Users")
                    + " (" + Columns(provider) + ") VALUES (" + placeholders + ")";
                await context.Database.ExecuteSqlRawAsync(insert, values, cancellation);
            }

            await database.MigrateAsync<HarmonyContext>();

            await using (var context = database.CreateContext<HarmonyContext>())
            {
                var after = await context.Users.AsNoTracking().SingleAsync(row => row.Id == user.Id, cancellation);
                (after.UserName, after.Email, after.PasswordHash, after.SecurityStamp, after.IsActive, after.EmailConfirmed)
                    .ShouldBe((user.UserName, user.Email, user.PasswordHash, user.SecurityStamp, user.IsActive, user.EmailConfirmed));
                after.RefreshToken.ShouldBeNull("no renewal token may stay stored in plain text (NFR-302)");
                (await context.UserSessions.CountAsync(cancellation)).ShouldBe(0);
                (await context.Database.GetPendingMigrationsAsync(cancellation)).ShouldBeEmpty();
            }
        }

        /// <summary>The columns the insert sets: every NOT NULL column of identity.Users, and the fields the test checks.</summary>
        private static readonly string[] ColumnNames =
        [
            "Id", "UserName", "NormalizedUserName", "Email", "NormalizedEmail", "FirstName", "LastName", "PasswordHash",
            "SecurityStamp", "IsActive", "EmailConfirmed", "RefreshToken", "RefreshTokenExpiryTime", "DateCreated",
            "IsDeleted", "PhoneNumberConfirmed", "TwoFactorEnabled", "AccessFailedCount", "LockoutEnabled",
        ];

        private static string Quote(RelationalProvider provider, string name) =>
            provider == RelationalProvider.SqlServer ? $"[{name}]" : $"\"{name}\"";

        private static string Columns(RelationalProvider provider) =>
            string.Join(", ", ColumnNames.Select(name => Quote(provider, name)));
    }
}
