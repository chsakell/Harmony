using Harmony.Integrations.SourceControl.Webhooks;
using Shouldly;
using Xunit;

namespace Harmony.Integrations.SourceControl.IntegrationTests.Webhooks
{
    /// <summary>
    /// The per-repository webhook lock (#40). The old lock removed a key's semaphore while others still waited on it,
    /// and a caller that timed out released a semaphore it never held; either let two deliveries run at once.
    /// A caller that has to wait gets a task that is not completed, so these checks need no delays.
    /// </summary>
    [Trait("Bug", "40")]
    public sealed class KeyedLockTests
    {
        private static readonly TimeSpan Long = TimeSpan.FromSeconds(30);

        private readonly KeyedLock keyedLock = new();
        private readonly CancellationToken cancellationToken = TestContext.Current.CancellationToken;

        [Fact]
        public async Task SecondCaller_WaitsUntilTheFirstReleases()
        {
            var first = (await keyedLock.TryAcquireAsync("repo", Long, cancellationToken)).ShouldNotBeNull();

            var second = keyedLock.TryAcquireAsync("repo", Long, cancellationToken);
            second.IsCompleted.ShouldBeFalse();

            first.Dispose();
            (await second.WaitAsync(Long, cancellationToken)).ShouldNotBeNull();
        }

        [Fact]
        public async Task Newcomer_WhileAReleasedWaiterHoldsTheLock_Waits()
        {
            var first = (await keyedLock.TryAcquireAsync("repo", Long, cancellationToken)).ShouldNotBeNull();
            var waiting = keyedLock.TryAcquireAsync("repo", Long, cancellationToken);

            first.Dispose();
            var second = (await waiting.WaitAsync(Long, cancellationToken)).ShouldNotBeNull();

            var newcomer = keyedLock.TryAcquireAsync("repo", Long, cancellationToken);
            newcomer.IsCompleted.ShouldBeFalse("a newcomer got the lock while the released waiter still held it");

            second.Dispose();
            (await newcomer.WaitAsync(Long, cancellationToken)).ShouldNotBeNull();
        }

        [Fact]
        public async Task CallerThatTimesOut_GetsNoLease_AndDoesNotFreeTheLock()
        {
            using var holder = (await keyedLock.TryAcquireAsync("repo", Long, cancellationToken)).ShouldNotBeNull();

            (await keyedLock.TryAcquireAsync("repo", TimeSpan.FromMilliseconds(1), cancellationToken)).ShouldBeNull();

            keyedLock.TryAcquireAsync("repo", Long, cancellationToken).IsCompleted.ShouldBeFalse();
        }

        [Fact]
        public async Task LeaseDisposedTwice_ReleasesOnce()
        {
            var first = (await keyedLock.TryAcquireAsync("repo", Long, cancellationToken)).ShouldNotBeNull();
            first.Dispose();
            first.Dispose();

            using var second = (await keyedLock.TryAcquireAsync("repo", Long, cancellationToken)).ShouldNotBeNull();

            keyedLock.TryAcquireAsync("repo", Long, cancellationToken).IsCompleted.ShouldBeFalse();
        }

        [Fact]
        public async Task CancelledWaiter_LeavesTheLockUsable()
        {
            var first = (await keyedLock.TryAcquireAsync("repo", Long, cancellationToken)).ShouldNotBeNull();
            using var cancellation = new CancellationTokenSource();

            var cancelled = keyedLock.TryAcquireAsync("repo", Long, cancellation.Token);
            await cancellation.CancelAsync();
            await Should.ThrowAsync<OperationCanceledException>(cancelled);

            first.Dispose();
            using var next = (await keyedLock.TryAcquireAsync("repo", TimeSpan.Zero, cancellationToken)).ShouldNotBeNull();
        }

        [Fact]
        public async Task DifferentKeys_DoNotBlockEachOther()
        {
            using var first = (await keyedLock.TryAcquireAsync("repo-1", Long, cancellationToken)).ShouldNotBeNull();

            using var other = (await keyedLock.TryAcquireAsync("repo-2", TimeSpan.Zero, cancellationToken)).ShouldNotBeNull();
        }
    }
}
