namespace Harmony.Infrastructure.IntegrationTests.Harness
{
    /// <summary>
    /// Waits on a condition, never on a fixed delay (spec #35, NFR-502). Every wait ends after <see cref="Bound"/>,
    /// shorter than the database command timeout, and then fails with a message that names what it waited for.
    /// </summary>
    public static class BoundedWait
    {
        public static readonly TimeSpan Bound = TimeSpan.FromSeconds(10);

        private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(50);

        public static async Task ForAsync(Task task, string what)
        {
            try
            {
                await task.WaitAsync(Bound);
            }
            catch (TimeoutException)
            {
                throw new TimeoutException($"Waited {Bound.TotalSeconds} s for {what}.");
            }
        }

        public static async Task<T> ForAsync<T>(Task<T> task, string what)
        {
            await ForAsync((Task)task, what);
            return await task;
        }

        /// <summary>Polls <paramref name="condition"/> until it holds.</summary>
        public static async Task UntilAsync(Func<Task<bool>> condition, string what)
        {
            using var timeout = new CancellationTokenSource(Bound);
            using var timer = new PeriodicTimer(PollInterval);
            do
            {
                if (await condition())
                {
                    return;
                }
            }
            while (await NextTickAsync(timer, timeout.Token));

            throw new TimeoutException($"Waited {Bound.TotalSeconds} s for {what}.");
        }

        private static async Task<bool> NextTickAsync(PeriodicTimer timer, CancellationToken cancellationToken)
        {
            try
            {
                return await timer.WaitForNextTickAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                return false;
            }
        }
    }
}
