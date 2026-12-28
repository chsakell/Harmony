using Harmony.Domain.Enums;
using Harmony.Infrastructure.IntegrationTests.Harness;
using Harmony.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Shouldly;
using Xunit;

namespace Harmony.Infrastructure.IntegrationTests.Migrations
{
    /// <summary>
    /// The upgrade that adds a sprint's completion time (spec #56): every stored sprint keeps its values and has no
    /// completion time, because the old schema never recorded one (NFR-601), on both providers.
    /// </summary>
    public class SprintDateCompletedMigrationTests(DatabaseServers servers)
    {
        private const string MigrationSuffix = "_AddSprintDateCompleted";

        [Theory]
        [BothProviders]
        [Trait("Requirement", "NFR-601")]
        public async Task Migrate_ExistingSprints_KeepValuesAndHaveNoCompletionTime(RelationalProvider provider)
        {
            var database = await TestDatabase.CreateEmptyAsync(servers, provider);
            var cancellation = TestContext.Current.CancellationToken;
            await using (var context = database.CreateContext<HarmonyContext>())
            {
                var migrations = context.Database.GetMigrations().ToList();
                var index = migrations.FindIndex(migration => migration.EndsWith(MigrationSuffix, StringComparison.Ordinal));
                index.ShouldBeGreaterThan(0, $"HarmonyContext needs a {provider} migration named *{MigrationSuffix} after an earlier one");
                await context.GetService<IMigrator>().MigrateAsync(migrations[index - 1], cancellation);
            }

            // The user, workspace and board tables do not change, so today's model writes them. The sprints are
            // plain SQL, because today's model has a column the old Sprints table lacks.
            var board = await TestBoard.CreateAsync(database);
            var completed = new OldSprint(Guid.NewGuid(), "Completed sprint", "Shipped it", SprintStatus.Completed,
                new DateTime(2026, 11, 2, 0, 0, 0, DateTimeKind.Unspecified),
                new DateTime(2026, 11, 16, 0, 0, 0, DateTimeKind.Unspecified),
                new DateTime(2026, 11, 1, 8, 0, 0, DateTimeKind.Unspecified));
            var idle = new OldSprint(Guid.NewGuid(), "Idle sprint", null, SprintStatus.Idle, null, null,
                new DateTime(2026, 11, 20, 8, 0, 0, DateTimeKind.Unspecified));
            await using (var context = database.CreateContext<HarmonyContext>())
            {
                foreach (var sprint in new[] { completed, idle })
                {
                    // A null column is left out, so the database stores its default, NULL. The table and column names
                    // are constants; the values are parameters.
                    var set = new (string Column, object? Value)[]
                    {
                        ("Id", sprint.Id), ("BoardId", board.Board.Id), ("Name", sprint.Name), ("Goal", sprint.Goal),
                        ("Status", (int)sprint.Status), ("StartDate", sprint.Start), ("EndDate", sprint.End),
                        ("DateCreated", sprint.Created),
                    }.Where(pair => pair.Value is not null).ToList();
                    var columns = string.Join(", ", set.Select(pair => Quote(provider, pair.Column)));
                    var placeholders = string.Join(", ", set.Select((_, index) => "{" + index + "}"));
                    var insert = "INSERT INTO " + Quote(provider, "Sprints") + " (" + columns + ") VALUES (" + placeholders + ")";
                    await context.Database.ExecuteSqlRawAsync(insert, set.Select(pair => pair.Value!), cancellation);
                }
            }

            await database.MigrateAsync<HarmonyContext>();

            await using (var context = database.CreateContext<HarmonyContext>())
            {
                var after = await context.Sprints.AsNoTracking()
                    .Where(sprint => sprint.BoardId == board.Board.Id)
                    .ToDictionaryAsync(sprint => sprint.Id, cancellation);
                after.Count.ShouldBe(2);
                foreach (var before in new[] { completed, idle })
                {
                    var stored = after[before.Id];
                    (stored.Name, stored.Goal, stored.Status, stored.StartDate, stored.EndDate, stored.DateCreated)
                        .ShouldBe((before.Name, before.Goal, before.Status, before.Start, before.End, before.Created));
                    stored.DateCompleted.ShouldBeNull("the old schema never recorded when a sprint was completed");
                }

                (await context.Database.GetPendingMigrationsAsync(cancellation)).ShouldBeEmpty();
            }
        }

        private sealed record OldSprint(Guid Id, string Name, string? Goal, SprintStatus Status, DateTime? Start,
            DateTime? End, DateTime Created);

        private static string Quote(RelationalProvider provider, string name) =>
            provider == RelationalProvider.SqlServer ? $"[{name}]" : $"\"{name}\"";
    }
}
