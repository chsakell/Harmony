using Harmony.Persistence.DbContext;
using Microsoft.Data.SqlClient;

namespace Harmony.Infrastructure.IntegrationTests.Harness
{
    /// <summary>
    /// Class fixture: like <see cref="RelationalDatabaseFixture"/>, the class's own fresh Harmony database per provider,
    /// but read under row versions (spec #35, NFR-505). On SQL Server it turns <c>READ_COMMITTED_SNAPSHOT</c> on, the
    /// Azure SQL default. On PostgreSQL it leaves the database as it is, because its Read Committed already reads row
    /// versions.
    /// </summary>
    public sealed class ReadCommittedSnapshotDatabaseFixture
    {
        private readonly Dictionary<RelationalProvider, Lazy<Task<TestDatabase>>> databases;

        public ReadCommittedSnapshotDatabaseFixture(DatabaseServers servers)
        {
            databases = Enum.GetValues<RelationalProvider>().ToDictionary(
                provider => provider,
                provider => new Lazy<Task<TestDatabase>>(() => CreateFreshAsync(servers, provider)));
        }

        public Task<TestDatabase> GetAsync(RelationalProvider provider) => databases[provider].Value;

        private static async Task<TestDatabase> CreateFreshAsync(DatabaseServers servers, RelationalProvider provider)
        {
            var database = await TestDatabase.CreateEmptyAsync(servers, provider);
            await database.MigrateAsync<HarmonyContext>();
            if (provider == RelationalProvider.SqlServer)
            {
                await TurnOnReadCommittedSnapshotAsync(database.ConnectionString);
            }

            return database;
        }

        // The option needs the database to itself: idle pooled connections from the migration are closed first, and
        // ROLLBACK IMMEDIATE ends any other session. The pool is cleared again so no test gets a connection it ended.
        private static async Task TurnOnReadCommittedSnapshotAsync(string connectionString)
        {
            await using (var connection = new SqlConnection(connectionString))
            {
                SqlConnection.ClearPool(connection);
                await connection.OpenAsync();
                await using var command = new SqlCommand("ALTER DATABASE CURRENT SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE", connection);
                await command.ExecuteNonQueryAsync();
            }

            await using var cleared = new SqlConnection(connectionString);
            SqlConnection.ClearPool(cleared);
        }
    }
}
