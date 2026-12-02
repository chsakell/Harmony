namespace Harmony.Integrations.SourceControl.Webhooks
{
    /// <summary>
    /// One asynchronous lock per key, held by one caller at a time. An entry lives while someone holds or waits for it
    /// and is removed when the last of them leaves, so a newcomer can never get a second lock for a key that is in use.
    /// It locks within one process; the SourceControl deployments run a single replica.
    /// </summary>
    public sealed class KeyedLock
    {
        private readonly Dictionary<string, Entry> entries = new(StringComparer.Ordinal);

        /// <summary>
        /// Waits up to <paramref name="timeout"/> for the lock on <paramref name="key"/>. Returns the lease to dispose
        /// when done, or null when the lock was not acquired in time.
        /// </summary>
        public async Task<IDisposable?> TryAcquireAsync(string key, TimeSpan timeout, CancellationToken cancellationToken)
        {
            Entry entry;

            lock (entries)
            {
                if (!entries.TryGetValue(key, out entry!))
                {
                    entry = new Entry();
                    entries.Add(key, entry);
                }

                entry.References++;
            }

            var acquired = false;

            try
            {
                acquired = await entry.Semaphore.WaitAsync(timeout, cancellationToken);
            }
            finally
            {
                if (!acquired)
                {
                    Leave(key, entry);
                }
            }

            return acquired ? new Lease(this, key, entry) : null;
        }

        private void Leave(string key, Entry entry)
        {
            lock (entries)
            {
                if (--entry.References == 0)
                {
                    entries.Remove(key);
                    entry.Semaphore.Dispose();
                }
            }
        }

        private sealed class Entry
        {
            public SemaphoreSlim Semaphore { get; } = new(1, 1);

            /// <summary>Holders and waiters; changed only under the dictionary lock.</summary>
            public int References { get; set; }
        }

        private sealed class Lease(KeyedLock owner, string key, Entry entry) : IDisposable
        {
            private int released;

            public void Dispose()
            {
                if (Interlocked.Exchange(ref released, 1) == 0)
                {
                    entry.Semaphore.Release();
                    owner.Leave(key, entry);
                }
            }
        }
    }
}
