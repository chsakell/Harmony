namespace Harmony.Application.Contracts.Persistence
{
    /// <summary>
    /// Locks a workspace's row for a rule that reads stored memberships and then writes them, such as the Admin rule of
    /// a member change (spec #35; ADR 2026-12-08-check-then-write-rules-lock-the-owning-row). The handler takes the
    /// lock before it reads, and commits once its write is stored; the cache eviction and the publish come after.
    /// </summary>
    public interface IWorkspaceLock
    {
        /// <summary>
        /// Starts a Read Committed transaction on the request's Harmony database context and locks the workspace's row
        /// first. A second lock of the same workspace waits until this one commits or is disposed. Throws
        /// <see cref="InvalidOperationException"/>, with no transaction left open, if the workspace's row does not exist.
        /// </summary>
        Task<ILockedTransaction> BeginAsync(Guid workspaceId, CancellationToken cancellationToken);
    }
}
