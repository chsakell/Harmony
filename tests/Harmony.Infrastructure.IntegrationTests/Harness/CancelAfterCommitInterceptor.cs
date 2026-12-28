using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Harmony.Infrastructure.IntegrationTests.Harness
{
    /// <summary>
    /// Cancels <see cref="Token"/> as soon as the context's transaction has committed, as a client that disconnects
    /// while the commit lands would (spec #35, NFR-504). A request that passes this token to its handler sees it
    /// cancelled for everything that runs after the commit.
    /// </summary>
    public sealed class CancelAfterCommitInterceptor : DbTransactionInterceptor
    {
        private readonly CancellationTokenSource cancellation = new();

        public CancellationToken Token => cancellation.Token;

        public override void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData) =>
            cancellation.Cancel();

        public override Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            cancellation.Cancel();
            return Task.CompletedTask;
        }
    }
}
