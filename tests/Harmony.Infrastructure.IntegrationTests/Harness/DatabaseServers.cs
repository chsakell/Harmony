using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Testcontainers.MongoDb;
using Testcontainers.MsSql;
using Testcontainers.PostgreSql;

namespace Harmony.Infrastructure.IntegrationTests.Harness
{
    /// <summary>
    /// The run's database servers: at most one disposable instance per engine (FR-001). Each starts the first time
    /// a test asks for it, so a run that selects only MongoDB tests starts no SQL Server or PostgreSQL container.
    /// The builders use no container name, no fixed host port and no volume (NFR-002): Testcontainers gives each
    /// container a random name and port, and its clean-up container (Ryuk) removes them if the process is killed.
    /// </summary>
    public sealed class DatabaseServers : IAsyncDisposable
    {
        private readonly Lazy<Task<MsSqlContainer>> sqlServer =
            new(() => DockerGuard.StartAsync(() => new MsSqlBuilder(ImageTags.SqlServer).Build()));

        private readonly Lazy<Task<PostgreSqlContainer>> postgreSql =
            new(() => DockerGuard.StartAsync(() => new PostgreSqlBuilder(ImageTags.PostgreSql).Build()));

        private readonly Lazy<Task<MongoDbContainer>> mongoDb =
            new(() => DockerGuard.StartAsync(() => new MongoDbBuilder(ImageTags.MongoDb).Build()));

        public Task<MsSqlContainer> GetSqlServerAsync() => sqlServer.Value;

        public Task<PostgreSqlContainer> GetPostgreSqlAsync() => postgreSql.Value;

        /// <summary>
        /// Redis has no Testcontainers module in this repository, so the generic builder runs the image; the port is
        /// random, as for the other engines.
        /// </summary>
        private readonly Lazy<Task<IContainer>> redis =
            new(() => DockerGuard.StartAsync(() => new ContainerBuilder(ImageTags.Redis)
                .WithPortBinding(RedisPort, assignRandomHostPort: true)
                .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Ready to accept connections"))
                .Build()));

        public const int RedisPort = 6379;

        public Task<MongoDbContainer> GetMongoDbAsync() => mongoDb.Value;

        public Task<IContainer> GetRedisAsync() => redis.Value;

        /// <summary>
        /// The StackExchange.Redis connection string of the run's Redis instance, as the hosts read it from
        /// <c>RedisConnectionString</c>.
        /// </summary>
        public async Task<string> GetRedisConnectionStringAsync()
        {
            var container = await GetRedisAsync();
            return $"{container.Hostname}:{container.GetMappedPublicPort(RedisPort)}";
        }

        public async ValueTask DisposeAsync()
        {
            await DisposeIfStartedAsync(sqlServer);
            await DisposeIfStartedAsync(postgreSql);
            await DisposeIfStartedAsync(mongoDb);
            await DisposeIfStartedAsync(redis);
        }

        /// <summary>
        /// Disposes only a container that started; a failed start has already disposed its own container.
        /// </summary>
        private static async Task DisposeIfStartedAsync<TContainer>(Lazy<Task<TContainer>> container)
            where TContainer : IContainer
        {
            if (container.IsValueCreated && container.Value.IsCompletedSuccessfully)
            {
                await container.Value.Result.DisposeAsync();
            }
        }
    }
}
