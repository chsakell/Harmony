namespace Harmony.Application.Contracts.Persistence
{
    /// <summary>
    /// Locks a board's row for a sprint lifecycle action that reads stored sprints and issues and then writes them
    /// (spec #56; ADR 2026-12-08-check-then-write-rules-lock-the-owning-row). The handler takes the lock before it reads,
    /// and commits once its writes are stored.
    /// </summary>
    public interface IBoardLock
    {
        /// <summary>
        /// Starts a Read Committed transaction on the request's Harmony database context and locks the board's row
        /// first. A second lock of the same board waits until this one commits or is disposed. Throws
        /// <see cref="InvalidOperationException"/>, with no transaction left open, if the board's row does not exist.
        /// </summary>
        Task<ILockedTransaction> BeginAsync(Guid boardId, CancellationToken cancellationToken);
    }
}
