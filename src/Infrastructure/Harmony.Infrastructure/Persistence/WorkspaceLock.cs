using System.Data;
using Harmony.Application.Contracts.Persistence;
using Harmony.Domain.Entities;
using Harmony.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;

namespace Harmony.Infrastructure.Persistence
{
    /// <summary>
    /// The workspace lock over the request's <see cref="HarmonyContext"/> (spec #35; ADR
    /// 2026-12-08-check-then-write-rules-lock-the-owning-row, rules 2 and 3): a Read Committed transaction whose first
    /// statement locks the workspace's row until the transaction ends.
    /// <list type="bullet">
    /// <item>PostgreSQL: <c>FOR NO KEY UPDATE</c>. Plain reads and the foreign-key checks of inserts into
    /// <c>Boards</c> and <c>UserWorkspaces</c> (<c>FOR KEY SHARE</c>) do not wait for it; <c>FOR UPDATE</c> would block
    /// those checks (NFR-509).</item>
    /// <item>SQL Server: <c>UPDLOCK, ROWLOCK</c>, an update lock on the row's key. Shared locks of reads and
    /// foreign-key checks do not wait for it; a second update lock does.</item>
    /// </list>
    /// The table and column names come from the EF model, and the workspace ID is a parameter.
    /// </summary>
    public sealed class WorkspaceLock(HarmonyContext context) : IWorkspaceLock
    {
        public async Task<ILockedTransaction> BeginAsync(Guid workspaceId, CancellationToken cancellationToken)
        {
            var lockStatement = LockStatement();
            var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
            try
            {
                // A missing row would lock nothing and leave member changes unserialized, so it fails instead.
                var locked = await context.Database.SqlQueryRaw<int>(lockStatement, workspaceId).ToListAsync(cancellationToken);
                if (locked.Count == 0)
                {
                    throw new InvalidOperationException($"Workspace {workspaceId} does not exist, so there is no row to lock.");
                }
            }
            catch
            {
                await transaction.DisposeAsync();
                throw;
            }

            return new LockedTransaction(transaction);
        }

        private string LockStatement()
        {
            var workspace = context.Model.FindEntityType(typeof(Workspace))
                ?? throw new InvalidOperationException($"{nameof(Workspace)} is not in the {nameof(HarmonyContext)} model.");
            var sql = context.GetService<ISqlGenerationHelper>();
            var table = sql.DelimitIdentifier(workspace.GetTableName()!, workspace.GetSchema());
            var id = sql.DelimitIdentifier(workspace.FindProperty(nameof(Workspace.Id))!.GetColumnName());
            // SqlQueryRaw<int> reads its scalar from a column named Value.
            var value = sql.DelimitIdentifier("Value");

            if (context.Database.IsNpgsql())
            {
                return $"SELECT 1 AS {value} FROM {table} WHERE {id} = {{0}} FOR NO KEY UPDATE";
            }

            if (context.Database.IsSqlServer())
            {
                return $"SELECT 1 AS {value} FROM {table} WITH (UPDLOCK, ROWLOCK) WHERE {id} = {{0}}";
            }

            throw new NotSupportedException($"The workspace lock does not support the provider {context.Database.ProviderName}.");
        }

        private sealed class LockedTransaction(IDbContextTransaction transaction) : ILockedTransaction
        {
            public Task CommitAsync() => transaction.CommitAsync(CancellationToken.None);

            public ValueTask DisposeAsync() => transaction.DisposeAsync();
        }
    }
}
