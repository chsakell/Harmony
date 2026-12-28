using Harmony.Application.Contracts.Persistence;
using Harmony.Domain.Entities;
using Harmony.Persistence.DbContext;

namespace Harmony.Infrastructure.Persistence
{
    /// <summary>
    /// The board lock over the request's <see cref="HarmonyContext"/> (spec #56; ADR
    /// 2026-12-08-check-then-write-rules-lock-the-owning-row, rules 2 and 3): a Read Committed transaction whose first
    /// statement locks the board's row until the transaction ends (<see cref="OwningRowLock{TEntity}"/>). It serializes
    /// the sprint lifecycle actions of one board. Plain reads and the foreign-key checks of inserts into <c>Sprints</c>
    /// and the board's other tables do not wait for it (NFR-603).
    /// </summary>
    public sealed class BoardLock(HarmonyContext context) : IBoardLock
    {
        private readonly OwningRowLock<Board> rowLock = new(context);

        public Task<ILockedTransaction> BeginAsync(Guid boardId, CancellationToken cancellationToken) =>
            rowLock.BeginAsync(boardId, cancellationToken);
    }
}
