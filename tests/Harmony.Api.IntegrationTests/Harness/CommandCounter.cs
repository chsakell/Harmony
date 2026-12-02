using System.Collections.Concurrent;
using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Harmony.Api.IntegrationTests.Harness
{
    /// <summary>
    /// Records the database commands the host's <c>HarmonyContext</c> sends inside a <see cref="Begin"/> block, on the
    /// same async flow only, so parallel tests do not count each other's commands (spec #27, NFR-203). Test-only: the
    /// factory adds it to the context's options.
    /// </summary>
    public sealed class CommandCounter : DbCommandInterceptor
    {
        private readonly AsyncLocal<Counting?> current = new();

        /// <summary>Starts counting on this async flow until the result is disposed.</summary>
        public Counting Begin()
        {
            var counting = new Counting(this, current.Value);
            current.Value = counting;
            return counting;
        }

        public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData,
            InterceptionResult<DbDataReader> result)
        {
            Record(command);
            return result;
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Record(command);
            return ValueTask.FromResult(result);
        }

        public override InterceptionResult<object> ScalarExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<object> result)
        {
            Record(command);
            return result;
        }

        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<object> result, CancellationToken cancellationToken = default)
        {
            Record(command);
            return ValueTask.FromResult(result);
        }

        public override InterceptionResult<int> NonQueryExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<int> result)
        {
            Record(command);
            return result;
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Record(command);
            return ValueTask.FromResult(result);
        }

        private void Record(DbCommand command) => current.Value?.Add(command.CommandText);

        /// <summary>The commands counted since <see cref="Begin"/>.</summary>
        public sealed class Counting(CommandCounter counter, Counting? previous) : IDisposable
        {
            private readonly ConcurrentQueue<string> commands = new();

            public IReadOnlyList<string> Commands => [.. commands];

            public void Dispose() => counter.current.Value = previous;

            internal void Add(string commandText) => commands.Enqueue(commandText);
        }
    }
}
