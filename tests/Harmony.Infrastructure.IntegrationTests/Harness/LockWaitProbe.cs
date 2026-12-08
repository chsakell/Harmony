using Microsoft.Data.SqlClient;
using Npgsql;

namespace Harmony.Infrastructure.IntegrationTests.Harness
{
    /// <summary>
    /// Asks the database, on a connection of its own, whether a request's session waits on a row lock of the
    /// <c>Workspaces</c> table (spec #35, NFR-502).
    /// <list type="bullet">
    /// <item>PostgreSQL: the backend waits on a lock (<c>pg_stat_activity.wait_event_type = 'Lock'</c>) and holds a
    /// <c>tuple</c> lock on <c>Workspaces</c>. A row-lock waiter holds the tuple lock and waits on the holder's
    /// transaction ID, so no <c>Workspaces</c> lock shows <c>granted = false</c>.</item>
    /// <item>SQL Server: the session has a <c>sys.dm_tran_locks</c> request in <c>WAIT</c> on a <c>KEY</c> resource of
    /// <c>Workspaces</c>.</item>
    /// </list>
    /// </summary>
    public sealed class LockWaitProbe(TestDatabase database)
    {
        private const string PostgreSql = """
            SELECT EXISTS (
                SELECT 1
                FROM pg_stat_activity activity
                JOIN pg_locks tuple_lock ON tuple_lock.pid = activity.pid
                WHERE activity.pid = @backend
                  AND activity.wait_event_type = 'Lock'
                  AND tuple_lock.locktype = 'tuple'
                  AND tuple_lock.relation = '"Workspaces"'::regclass)
            """;

        private const string SqlServer = """
            SELECT CASE WHEN EXISTS (
                SELECT 1
                FROM sys.dm_tran_locks request
                JOIN sys.partitions partition_row ON partition_row.hobt_id = request.resource_associated_entity_id
                WHERE request.request_session_id = @backend
                  AND request.request_status = 'WAIT'
                  AND request.resource_type = 'KEY'
                  AND request.resource_database_id = DB_ID()
                  AND partition_row.object_id = OBJECT_ID(N'Workspaces'))
            THEN CAST(1 AS bit) ELSE CAST(0 AS bit) END
            """;

        public async Task<bool> IsWaitingOnWorkspaceRowAsync(int backendId)
        {
            switch (database.Provider)
            {
                case RelationalProvider.PostgreSql:
                    await using (var connection = new NpgsqlConnection(database.ConnectionString))
                    {
                        await connection.OpenAsync();
                        await using var command = new NpgsqlCommand(PostgreSql, connection);
                        command.Parameters.AddWithValue("backend", backendId);
                        return (bool)(await command.ExecuteScalarAsync())!;
                    }
                case RelationalProvider.SqlServer:
                    await using (var connection = new SqlConnection(database.ConnectionString))
                    {
                        await connection.OpenAsync();
                        await using var command = new SqlCommand(SqlServer, connection);
                        command.Parameters.AddWithValue("@backend", (short)backendId);
                        return (bool)(await command.ExecuteScalarAsync())!;
                    }
                default:
                    throw new ArgumentOutOfRangeException(nameof(database), database.Provider, null);
            }
        }
    }
}
