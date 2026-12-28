using System.Data.Common;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Harmony.Infrastructure.IntegrationTests.Harness
{
    /// <summary>
    /// Holds a request at its first write, after its rule checks and before the database runs the write (spec #35,
    /// NFR-502; spec #56, FR-614). Without arguments, the first command that updates or deletes <c>UserBoards</c> or
    /// <c>UserWorkspaces</c> matches. With table names, the first command that inserts into, updates or deletes from
    /// one of them matches. The matching command completes <see cref="Paused"/> and waits until <see cref="Release"/>
    /// is called. It arms once: later commands run at once. The owning-row lock's own statement is a SELECT and never
    /// matches.
    /// </summary>
    public sealed partial class PauseAtFirstWriteInterceptor : DbCommandInterceptor
    {
        private readonly TaskCompletionSource paused = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Regex write;
        private int armed = 1;

        public PauseAtFirstWriteInterceptor() => write = MembershipWrite();

        public PauseAtFirstWriteInterceptor(params string[] tables) =>
            // INSERT INTO [Sprints] / UPDATE "Cards" / DELETE FROM [Sprints] / MERGE [Cards], with an optional schema.
            write = new Regex(
                $@"\b(INSERT\s+INTO|UPDATE|DELETE\s+FROM|MERGE)\s+(\S+\.)?[\[""]?({string.Join('|', tables.Select(Regex.Escape))})[\]""]?(\s|$)",
                RegexOptions.IgnoreCase);

        /// <summary>Completes when the request reaches its first matching write.</summary>
        public Task Paused => paused.Task;

        /// <summary>Lets the paused write run.</summary>
        public void Release() => released.TrySetResult();

        public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData,
            InterceptionResult<DbDataReader> result)
        {
            PauseIfFirstWrite(command).GetAwaiter().GetResult();
            return result;
        }

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            await PauseIfFirstWrite(command);
            return result;
        }

        public override InterceptionResult<int> NonQueryExecuting(DbCommand command, CommandEventData eventData,
            InterceptionResult<int> result)
        {
            PauseIfFirstWrite(command).GetAwaiter().GetResult();
            return result;
        }

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            await PauseIfFirstWrite(command);
            return result;
        }

        private Task PauseIfFirstWrite(DbCommand command)
        {
            if (!write.IsMatch(command.CommandText) || Interlocked.Exchange(ref armed, 0) == 0)
            {
                return Task.CompletedTask;
            }

            paused.TrySetResult();
            return released.Task;
        }

        // UPDATE [UserBoards] / DELETE FROM "UserWorkspaces", with an optional schema, on either provider.
        [GeneratedRegex(@"\b(UPDATE|DELETE\s+FROM)\s+(\S+\.)?[\[""]?(UserBoards|UserWorkspaces)[\]""]?", RegexOptions.IgnoreCase)]
        private static partial Regex MembershipWrite();
    }
}
