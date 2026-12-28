using Harmony.Application.Configurations;
using Harmony.Application.Contracts.Services;
using Harmony.Application.Contracts.Services.Identity;
using Harmony.Application.Features.Boards.Commands.RemoveUserBoard;
using Harmony.Application.Features.Boards.Commands.SetUserBoardAccess;
using Harmony.Application.Features.Boards.Commands.UpdateUserBoardAccess;
using Harmony.Application.Features.Workspaces.Commands.RemoveMember;
using Harmony.Domain.Enums;
using Harmony.Infrastructure.Persistence;
using Harmony.Infrastructure.Repositories;
using Harmony.Infrastructure.Services.Authorization;
using Harmony.Persistence.DbContext;
using Harmony.Persistence.Identity;
using Harmony.Shared.Wrapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Harmony.Infrastructure.IntegrationTests.Harness
{
    /// <summary>
    /// One member-change request, as one request scope in the Api (spec #35): its own <see cref="HarmonyContext"/>, the
    /// real handler over the real repositories, and recording stand-ins for the cache and the publisher. Its connection
    /// is opened up front, so <see cref="BackendId"/> names the database session the request runs on. Pass a
    /// <see cref="PauseAtFirstWriteInterceptor"/> to hold the request at its first membership write, or a
    /// <see cref="CancelAfterCommitInterceptor"/> to cancel its token as its commit lands.
    /// </summary>
    public sealed class MemberChangeRequest : IAsyncDisposable
    {
        private readonly HarmonyUser actor;

        private MemberChangeRequest(HarmonyContext context, HarmonyUser actor)
        {
            Context = context;
            this.actor = actor;
            Publisher = new RecordingNotificationsPublisher(InTransaction);
            Cache = new RecordingCacheService(InTransaction);
        }

        public HarmonyContext Context { get; }

        /// <summary>PostgreSQL's <c>pg_backend_pid()</c> or SQL Server's <c>@@SPID</c> of the request's connection.</summary>
        public int BackendId { get; private set; }

        public RecordingNotificationsPublisher Publisher { get; }

        public RecordingCacheService Cache { get; }

        public static async Task<MemberChangeRequest> StartAsync(TestDatabase database, HarmonyUser actor,
            params IInterceptor[] interceptors)
        {
            var context = database.CreateContext<HarmonyContext>(interceptors);
            var request = new MemberChangeRequest(context, actor);
            await context.Database.OpenConnectionAsync();
            await using var command = context.Database.GetDbConnection().CreateCommand();
            command.CommandText = database.Provider == RelationalProvider.PostgreSql ? "SELECT pg_backend_pid()" : "SELECT CAST(@@SPID AS int)";
            request.BackendId = Convert.ToInt32(await command.ExecuteScalarAsync());
            return request;
        }

        public async Task<Result<UpdateUserBoardAccessResponse>> ChangeRoleAsync(Guid boardId, string userId, UserBoardAccess access,
            CancellationToken cancellationToken = default) =>
            await new UpdateUserBoardAccessCommandHandler(
                    new UserBoardRepository(Context),
                    CurrentUser(),
                    Cache,
                    new ResourceAccessService(Context),
                    new WorkspaceLock(Context),
                    new FormattingLocalizer<UpdateUserBoardAccessCommandHandler>())
                .Handle(new UpdateUserBoardAccessCommand(boardId, userId, access), cancellationToken);

        public async Task<Result<RemoveUserBoardResponse>> RemoveFromBoardAsync(Guid boardId, string userId,
            CancellationToken cancellationToken = default) =>
            await new RemoveUserBoardCommandHandler(
                    new UserBoardRepository(Context),
                    CurrentUser(),
                    Publisher,
                    new BoardRepository(Context),
                    Options.Create(new AppEndpointConfiguration { FrontendUrl = "https://harmony.test" }),
                    Cache,
                    new ResourceAccessService(Context),
                    new WorkspaceLock(Context),
                    new FormattingLocalizer<RemoveUserBoardCommandHandler>())
                .Handle(new RemoveUserBoardCommand(boardId, userId), cancellationToken);

        public async Task<Result<bool>> RemoveFromWorkspaceAsync(Guid workspaceId, string userId,
            CancellationToken cancellationToken = default) =>
            await new RemoveWorkspaceMemberCommandHandler(
                    new UserWorkspaceRepository(Context),
                    CurrentUser(),
                    new WorkspaceRepository(Context, Substitute.For<IUserService>()),
                    Publisher,
                    Cache,
                    new WorkspaceLock(Context),
                    new FormattingLocalizer<RemoveWorkspaceMemberCommandHandler>())
                .Handle(new RemoveWorkspaceMemberCommand { WorkspaceId = workspaceId, UserId = userId }, cancellationToken);

        public ValueTask DisposeAsync() => Context.DisposeAsync();

        private bool InTransaction() => Context.Database.CurrentTransaction is not null;

        private ICurrentUserService CurrentUser()
        {
            var currentUser = Substitute.For<ICurrentUserService>();
            currentUser.UserId.Returns(actor.Id);
            currentUser.FullName.Returns($"{actor.FirstName} {actor.LastName}");
            return currentUser;
        }
    }
}
