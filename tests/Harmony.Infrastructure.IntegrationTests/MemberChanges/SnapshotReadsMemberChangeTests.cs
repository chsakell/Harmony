using Harmony.Application.Authorization;
using Harmony.Domain.Enums;
using Harmony.Infrastructure.IntegrationTests.Harness;
using Harmony.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace Harmony.Infrastructure.IntegrationTests.MemberChanges
{
    /// <summary>
    /// The workspace lock also holds when reads use row versions (spec #35, NFR-505): FR-503's first case on a database
    /// with <c>READ_COMMITTED_SNAPSHOT ON</c> (SQL Server) and on a plain database (PostgreSQL, whose Read Committed
    /// already reads row versions).
    /// </summary>
    public class SnapshotReadsMemberChangeTests(ReadCommittedSnapshotDatabaseFixture databases) : IClassFixture<ReadCommittedSnapshotDatabaseFixture>
    {
        [Theory]
        [BothProviders]
        [Trait("Requirement", "NFR-505")]
        [Trait("Requirement", "NFR-502")]
        public async Task RoleChanges_CompetingUnderSnapshotReads_SecondIsRefused(RelationalProvider provider)
        {
            var database = await databases.GetAsync(provider);
            if (provider == RelationalProvider.SqlServer)
            {
                (await IsReadCommittedSnapshotOnAsync(database)).ShouldBeTrue("the SQL Server test database should read under row versions");
            }

            var workspace = await MemberChangeWorkspace.CreateAsync(database);
            var a = await workspace.AdminAsync();
            var b = await workspace.AdminAsync();

            var outcome = await MemberChangeRace.RunAsync(workspace.Database,
                a, request => request.ChangeRoleAsync(workspace.Board.Id, b.Id, UserBoardAccess.Member),
                b, request => request.ChangeRoleAsync(workspace.Board.Id, a.Id, UserBoardAccess.Member));

            outcome.SecondWaited.ShouldBeTrue("the second role change should wait on the workspace row");
            outcome.First.Succeeded.ShouldBeTrue();
            outcome.Second.ShouldBeConflict(AccessMessages.LastBoardAdmin);
            (await workspace.AdminsAsync()).ShouldBe([a.Id]);
        }

        private static async Task<bool> IsReadCommittedSnapshotOnAsync(TestDatabase database)
        {
            await using var context = database.CreateContext<HarmonyContext>();
            return await context.Database
                .SqlQueryRaw<bool>("SELECT is_read_committed_snapshot_on AS [Value] FROM sys.databases WHERE name = DB_NAME()")
                .SingleAsync(TestContext.Current.CancellationToken);
        }
    }
}
