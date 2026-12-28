using Harmony.Application.Contracts.Persistence;
using Harmony.Domain.Entities;
using Harmony.Persistence.DbContext;

namespace Harmony.Infrastructure.Persistence
{
    /// <summary>
    /// The workspace lock over the request's <see cref="HarmonyContext"/> (spec #35; ADR
    /// 2026-12-08-check-then-write-rules-lock-the-owning-row, rules 2 and 3): a Read Committed transaction whose first
    /// statement locks the workspace's row until the transaction ends (<see cref="OwningRowLock{TEntity}"/>). Plain
    /// reads and the foreign-key checks of inserts into <c>Boards</c> and <c>UserWorkspaces</c> do not wait for it
    /// (NFR-509).
    /// </summary>
    public sealed class WorkspaceLock(HarmonyContext context) : IWorkspaceLock
    {
        private readonly OwningRowLock<Workspace> rowLock = new(context);

        public Task<ILockedTransaction> BeginAsync(Guid workspaceId, CancellationToken cancellationToken) =>
            rowLock.BeginAsync(workspaceId, cancellationToken);
    }
}
