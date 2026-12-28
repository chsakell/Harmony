using System.Data.Common;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Harmony.Infrastructure.IntegrationTests.Harness
{
    /// <summary>
    /// Forces a failure in the middle of a request (spec #56, FR-613): the first command that updates the named table
    /// throws before the database runs it. It arms once. Use it to prove that the writes stored before the failure are
    /// rolled back with it.
    /// </summary>
    public sealed class FailOnWriteInterceptor(string table) : DbCommandInterceptor
    {
        private readonly Regex update = new($@"\bUPDATE\s+(\S+\.)?[\[""]?{Regex.Escape(table)}[\]""]?(\s|$)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private int armed = 1;

        /// <summary>Whether the failure was thrown.</summary>
        public bool Failed => armed == 0;

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            ThrowIfArmed(command);
            return ValueTask.FromResult(result);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            ThrowIfArmed(command);
            return ValueTask.FromResult(result);
        }

        private void ThrowIfArmed(DbCommand command)
        {
            if (update.IsMatch(command.CommandText) && Interlocked.Exchange(ref armed, 0) == 1)
            {
                throw new InvalidOperationException($"Forced failure at the first UPDATE of {table}.");
            }
        }
    }
}
