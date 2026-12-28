namespace Harmony.Application.Contracts.Persistence
{
    /// <summary>
    /// The transaction that holds an owning-row lock (<see cref="IWorkspaceLock"/>, <see cref="IBoardLock"/>). The
    /// repositories' saves inside it join it.
    /// </summary>
    public interface ILockedTransaction : IAsyncDisposable
    {
        /// <summary>
        /// Stores the changes and releases the lock. Disposing without a commit rolls back. It takes no cancellation
        /// token: once a commit starts, a cancelled request must not leave the client unsure whether it was stored. The
        /// work that follows a commit runs without the request's token for the same reason.
        /// </summary>
        Task CommitAsync();
    }
}
