using System.Reflection;
using Harmony.Application.Configurations;
using Harmony.Application.Contracts.Services;
using Harmony.Application.Features.Sprints.Commands.CompleteSprint;
using Harmony.Application.Features.Sprints.Commands.DeleteSprint;
using Harmony.Infrastructure.Persistence;
using Harmony.Infrastructure.Repositories;
using Harmony.Infrastructure.Services.Management;
using Harmony.Persistence.DbContext;
using Harmony.Persistence.Identity;
using Harmony.Shared.Wrapper;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Harmony.Infrastructure.IntegrationTests.Harness
{
    /// <summary>
    /// One sprint lifecycle request, as one request scope in the Api (spec #56): its own <see cref="HarmonyContext"/>,
    /// the real handler over the real repositories and the real <see cref="CardService"/>, an <see cref="IMediator"/>
    /// that throws if called (NFR-603), and a fixed clock. Its connection is opened up front, so <see cref="BackendId"/>
    /// names the database session the request runs on.
    /// </summary>
    public sealed class SprintLifecycleRequest : IAsyncDisposable
    {
        private readonly HarmonyUser actor;

        private SprintLifecycleRequest(HarmonyContext context, HarmonyUser actor, TimeProvider clock)
        {
            Context = context;
            this.actor = actor;
            Clock = clock;
        }

        public HarmonyContext Context { get; }

        public TimeProvider Clock { get; }

        /// <summary>PostgreSQL's <c>pg_backend_pid()</c> or SQL Server's <c>@@SPID</c> of the request's connection.</summary>
        public int BackendId { get; private set; }

        /// <summary>The mediator the handler and the card service get. Any call throws.</summary>
        public IMediator Mediator { get; } = ThrowingMediator.Create();

        public static async Task<SprintLifecycleRequest> StartAsync(TestDatabase database, HarmonyUser actor,
            TimeProvider? clock = null, params IInterceptor[] interceptors)
        {
            var context = database.CreateContext<HarmonyContext>(interceptors);
            var request = new SprintLifecycleRequest(context, actor,
                clock ?? new FixedTimeProvider(new DateTimeOffset(2027, 1, 15, 17, 30, 0, TimeSpan.Zero)));
            await context.Database.OpenConnectionAsync();
            await using var command = context.Database.GetDbConnection().CreateCommand();
            command.CommandText = database.Provider == RelationalProvider.PostgreSql ? "SELECT pg_backend_pid()" : "SELECT CAST(@@SPID AS int)";
            request.BackendId = Convert.ToInt32(await command.ExecuteScalarAsync());
            return request;
        }

        public async Task<Result<bool>> CompleteAsync(CompleteSprintCommand command, CancellationToken cancellationToken = default) =>
            await new CompleteSprintCommandHandler(
                    CurrentUser(),
                    new SprintRepository(Context),
                    new BoardRepository(Context),
                    CardRepository(),
                    CardService(),
                    new BoardLock(Context),
                    Clock,
                    new FormattingLocalizer<CompleteSprintCommandHandler>())
                .Handle(command, cancellationToken);

        public async Task<Result<bool>> DeleteAsync(DeleteSprintCommand command, CancellationToken cancellationToken = default) =>
            await new DeleteSprintCommandHandler(
                    CurrentUser(),
                    new SprintRepository(Context),
                    CardRepository(),
                    CardService(),
                    new RetrospectiveRepository(Context),
                    new BoardLock(Context),
                    new FormattingLocalizer<DeleteSprintCommandHandler>())
                .Handle(command, cancellationToken);

        public ValueTask DisposeAsync() => Context.DisposeAsync();

        private CardRepository CardRepository() => new(Context, new PassThroughCacheService());

        private CardService CardService() => new(
            CardRepository(),
            new BoardRepository(Context),
            new IssueTypeRepository(Context),
            new BoardListRepository(Context),
            Options.Create(new AppEndpointConfiguration()),
            Mediator);

        private ICurrentUserService CurrentUser()
        {
            var currentUser = Substitute.For<ICurrentUserService>();
            currentUser.UserId.Returns(actor.Id);
            return currentUser;
        }

        /// <summary>An <see cref="IMediator"/> whose every member throws: a lifecycle handler dispatches nothing.</summary>
        public class ThrowingMediator : DispatchProxy
        {
            public static IMediator Create() => Create<IMediator, ThrowingMediator>();

            protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
                throw new InvalidOperationException(
                    $"A sprint lifecycle request called IMediator.{targetMethod?.Name}, which NFR-603 forbids under the board lock.");
        }
    }
}
