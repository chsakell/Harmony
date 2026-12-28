using Harmony.Domain.Entities;
using Harmony.Domain.Enums;
using Harmony.Infrastructure.IntegrationTests.Harness;
using Harmony.Persistence.DbContext;
using Harmony.Persistence.Identity;
using Harmony.Shared.Wrapper;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace Harmony.Infrastructure.IntegrationTests.MemberChanges
{
    /// <summary>
    /// A workspace for the member-change tests (spec #35): its creator, who is not a board member, and one board.
    /// Members join the workspace and, with a role, the board.
    /// </summary>
    public sealed record MemberChangeWorkspace(TestDatabase Database, TestData Data, HarmonyUser Creator, Workspace Workspace, Board Board)
    {
        public static async Task<MemberChangeWorkspace> CreateAsync(TestDatabase database)
        {
            var data = new TestData(database);
            var creator = await data.UserAsync();
            var workspace = await data.WorkspaceAsync(creator);
            await data.WorkspaceMemberAsync(workspace, creator);
            var board = await data.BoardAsync(workspace, creator);
            return new MemberChangeWorkspace(database, data, creator, workspace, board);
        }

        /// <summary>A new workspace member who is an Admin of every board given.</summary>
        public async Task<HarmonyUser> AdminAsync(params Board[] boards)
        {
            var user = await Data.UserAsync();
            await Data.WorkspaceMemberAsync(Workspace, user);
            foreach (var board in boards.DefaultIfEmpty(Board))
            {
                await Data.BoardMemberAsync(board, user, UserBoardAccess.Admin);
            }

            return user;
        }

        public Task<Board> BoardAsync() => Data.BoardAsync(Workspace, Creator);

        public async Task<List<string>> AdminsAsync(Board? board = null)
        {
            await using var context = Database.CreateContext<HarmonyContext>();
            var boardId = (board ?? Board).Id;
            return await context.UserBoards
                .Where(row => row.BoardId == boardId && row.Access == UserBoardAccess.Admin)
                .Select(row => row.UserId)
                .ToListAsync();
        }

        public async Task<UserBoardAccess?> RoleAsync(HarmonyUser user, Board? board = null)
        {
            await using var context = Database.CreateContext<HarmonyContext>();
            var boardId = (board ?? Board).Id;
            return await context.UserBoards
                .Where(row => row.BoardId == boardId && row.UserId == user.Id)
                .Select(row => (UserBoardAccess?)row.Access)
                .SingleOrDefaultAsync();
        }

        public async Task<bool> IsWorkspaceMemberAsync(HarmonyUser user)
        {
            await using var context = Database.CreateContext<HarmonyContext>();
            return await context.UserWorkspaces.AnyAsync(row => row.WorkspaceId == Workspace.Id && row.UserId == user.Id);
        }
    }

    /// <summary>
    /// Forces two member changes to compete (spec #35, NFR-502). The first request is paused at its first membership
    /// write, after its Admin-rule check. The second starts, and the first is released once the second has finished
    /// or the database reports it waiting on the workspace's row. No step waits on a fixed delay.
    /// </summary>
    public static class MemberChangeRace
    {
        public static async Task<RaceOutcome<TFirst, TSecond>> RunAsync<TFirst, TSecond>(TestDatabase database,
            HarmonyUser firstActor, Func<MemberChangeRequest, Task<TFirst>> first,
            HarmonyUser secondActor, Func<MemberChangeRequest, Task<TSecond>> second)
        {
            var pause = new PauseAtFirstWriteInterceptor();
            await using var firstRequest = await MemberChangeRequest.StartAsync(database, firstActor, pause);
            await using var secondRequest = await MemberChangeRequest.StartAsync(database, secondActor);
            var probe = new LockWaitProbe(database);

            var firstTask = Task.Run(() => first(firstRequest));
            try
            {
                await BoundedWait.ForAsync(Task.WhenAny(pause.Paused, firstTask), "the first request to pause at its first membership write");
                if (!pause.Paused.IsCompleted)
                {
                    throw new InvalidOperationException($"The first request finished without a membership write: {await firstTask}.");
                }

                var secondTask = Task.Run(() => second(secondRequest));
                await BoundedWait.UntilAsync(
                    async () => secondTask.IsCompleted || await probe.IsWaitingOnWorkspaceRowAsync(secondRequest.BackendId),
                    "the second request to finish or to wait on the workspace's row");
                var secondWaited = !secondTask.IsCompleted;

                pause.Release();
                var firstResult = await BoundedWait.ForAsync(firstTask, "the first request to finish after its release");
                var secondResult = await BoundedWait.ForAsync(secondTask, "the second request to finish after the first");

                return new RaceOutcome<TFirst, TSecond>(firstResult, secondResult, secondWaited, firstRequest, secondRequest);
            }
            finally
            {
                pause.Release();
            }
        }

        /// <summary>The handler's 409: a failed result with <see cref="ResultCode.Conflict"/> and exactly this message.</summary>
        public static void ShouldBeConflict(this IResult result, string message)
        {
            result.Succeeded.ShouldBeFalse($"the request should be refused with \"{message}\"");
            result.Code.ShouldBe(ResultCode.Conflict);
            result.Messages.ShouldBe([message]);
        }

        /// <summary>No cache eviction or publish of either request ran while its transaction was open (NFR-504).</summary>
        public static void ShouldCallCacheAndPublisherOnlyOutsideTransactions<TFirst, TSecond>(this RaceOutcome<TFirst, TSecond> outcome)
        {
            foreach (var request in new[] { outcome.FirstRequest, outcome.SecondRequest })
            {
                request.Cache.Evicted.Where(call => call.InTransaction).ShouldBeEmpty("a cache eviction ran inside the transaction");
                request.Publisher.Published.Where(call => call.InTransaction).ShouldBeEmpty("a publish ran inside the transaction");
            }
        }
    }

    /// <param name="SecondWaited">The database reported the second request waiting on the workspace's row before the
    /// first was released.</param>
    public sealed record RaceOutcome<TFirst, TSecond>(TFirst First, TSecond Second, bool SecondWaited,
        MemberChangeRequest FirstRequest, MemberChangeRequest SecondRequest);
}
