using Microsoft.Data.SqlClient;
using Npgsql;

namespace Harmony.Infrastructure.IntegrationTests.Harness
{
    /// <summary>
    /// Ends another session from a connection of its own, as the database does to a deadlock victim or an
    /// administrator to a stuck session (spec #35, NFR-506): <c>pg_terminate_backend</c> on PostgreSQL, <c>KILL</c> on
    /// SQL Server. The session's open transaction is rolled back.
    /// </summary>
    public static class DatabaseSession
    {
        public static async Task TerminateAsync(TestDatabase database, int backendId)
        {
            switch (database.Provider)
            {
                case RelationalProvider.PostgreSql:
                    await using (var connection = new NpgsqlConnection(database.ConnectionString))
                    {
                        await connection.OpenAsync();
                        await using var command = new NpgsqlCommand("SELECT pg_terminate_backend(@backend)", connection);
                        command.Parameters.AddWithValue("backend", backendId);
                        await command.ExecuteScalarAsync();
                    }

                    break;
                case RelationalProvider.SqlServer:
                    await using (var connection = new SqlConnection(database.ConnectionString))
                    {
                        await connection.OpenAsync();
                        // KILL takes no parameters; the session id is an int.
                        await using var command = new SqlCommand($"KILL {backendId:D}", connection);
                        await command.ExecuteNonQueryAsync();
                    }

                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(database), database.Provider, null);
            }
        }
    }
}
