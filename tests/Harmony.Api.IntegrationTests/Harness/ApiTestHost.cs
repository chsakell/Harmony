using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using Grpc.Net.Client;
using Harmony.Infrastructure.IntegrationTests.Harness;
using Harmony.Integrations.SourceControl.Protos;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Harmony.Api.IntegrationTests.Harness
{
    /// <summary>
    /// The run's test host (assembly fixture). The first <see cref="GetAsync"/> starts, once: a disposable
    /// PostgreSQL container (random name and port, no volume; NFR-002), an empty temporary folder that becomes the
    /// process's current directory (the Api resolves its <c>Files</c> folder from it and creates it; plan, Flagged
    /// concern 3(b), and #48), and the Api on a new database, which the Api's own startup migrates and seeds (FR-001).
    /// A run that selects only pure tests starts nothing. <see cref="DisposeAsync"/> undoes only what started.
    /// </summary>
    public sealed class ApiTestHost : IAsyncDisposable
    {
        private readonly Lazy<Task> started;
        private PostgreSqlContainer? container;
        private string? folder;
        private string? previousDirectory;
        private HarmonyApiFactory? factory;
        private string? databaseName;
        private string? signingKey;
        private readonly List<HarmonyApiFactory> extraFactories = [];
        private TestUser? owner;
        private TestUser? nonMember;
        private TestUser? observer;
        private TestUser? boardMember;
        private TestUser? workspaceInsider;
        private TestUser? publicReader;
        private TestTokens? tokens;

        public ApiTestHost()
        {
            started = new Lazy<Task>(StartAsync);
        }

        public IServiceProvider Services => Started(factory).Services;

        /// <summary>The name of this run's database on the container.</summary>
        public string DatabaseName => Started(databaseName);

        /// <summary>The JWT signing key generated for this run (FR-007; spec #44, FR-301).</summary>
        public string SigningKey => Started(signingKey);

        public string ContainerName => Started(container).Name;

        /// <summary>The temporary folder that is the current directory while the host runs.</summary>
        public string Folder => Started(folder);

        /// <summary>The user every fixture makes a member of its workspace and the Admin of its board.</summary>
        public TestUser Owner => Started(owner);

        /// <summary>The user no fixture gives any membership.</summary>
        public TestUser NonMember => Started(nonMember);

        /// <summary>The role rules' Observer: each role fixture makes them a workspace member and a board Observer (spec #27).</summary>
        public TestUser Observer => Started(observer);

        /// <summary>The role rules' Board Member: each role fixture makes them a workspace member and a board Member (spec #27).</summary>
        public TestUser BoardMember => Started(boardMember);

        /// <summary>The role rules' workspace insider: each role fixture makes them a workspace member only (spec #27).</summary>
        public TestUser WorkspaceInsider => Started(workspaceInsider);

        /// <summary>The role rules' public reader: no fixture gives them any membership (spec #27).</summary>
        public TestUser PublicReader => Started(publicReader);

        /// <summary>Issues tokens signed with the run's key.</summary>
        public TestTokens Tokens => Started(tokens);

        /// <summary>Records what the Api publishes to the broker (FR-006).</summary>
        public RecordingNotificationsPublisher Publisher => Started(factory).Publisher;

        public SourceControlService.SourceControlServiceClient SourceControlClient => Started(factory).SourceControlClient;

        public IReadOnlyList<ServiceDescriptor> ServiceDescriptors => Started(factory).ServiceDescriptors;

        /// <summary>Which endpoint routing selected for each request with <see cref="RequestRecorder.HeaderName"/>.</summary>
        public RequestRecorder Recorder => Started(factory).Recorder;

        /// <summary>Every log entry the host has written (spec #27, NFR-206).</summary>
        public CapturedLogs Logs => Started(factory).Logs;

        /// <summary>Counts the database commands of a block of test code (spec #27, NFR-203).</summary>
        public CommandCounter Commands => Started(factory).Commands;

        /// <summary>Counts password-hash verifications by password (spec #44, NFR-304).</summary>
        public PasswordHashCounter PasswordHashes => Started(factory).PasswordHashes;

        /// <summary>
        /// Starts a PostgreSQL container through <see cref="DockerGuard"/>; <paramref name="configure"/> lets a test
        /// point it at an unreachable Docker endpoint (FR-003).
        /// </summary>
        public static Task<PostgreSqlContainer> StartPostgreSqlAsync(Func<PostgreSqlBuilder, PostgreSqlBuilder>? configure = null) =>
            DockerGuard.StartAsync(() =>
            {
                var builder = new PostgreSqlBuilder(ImageTags.PostgreSql);
                return (configure is null ? builder : configure(builder)).Build();
            });

        public async Task<ApiTestHost> GetAsync()
        {
            await started.Value;
            return this;
        }

        /// <summary>
        /// A client for the in-memory server. HTTPS base address and no redirects, so UseHttpsRedirection never
        /// answers in place of the endpoint. With a <paramref name="token"/>, every request carries it as a bearer token.
        /// </summary>
        public HttpClient CreateClient(string? token = null) => Started(factory).CreateApiClient(token);

        /// <summary>
        /// A gRPC channel to the in-memory server, with no credentials (FR-105). HTTPS address, for the same reason as
        /// <see cref="CreateClient"/>.
        /// </summary>
        public GrpcChannel CreateGrpcChannel() =>
            GrpcChannel.ForAddress("https://localhost", new GrpcChannelOptions { HttpHandler = Started(factory).Server.CreateHandler() });

        /// <summary>
        /// The settings every host of the run gets, on top of the factory's own: the run's signing key (spec #44,
        /// FR-301).
        /// </summary>
        public Dictionary<string, string?> DefaultSettings() => new()
        {
            ["IdentityConfiguration:SigningKey"] = Started(signingKey),
            // Every test signs in from the same (null) address; the rate-limit tests remove this (spec #44, FR-330).
            ["IdentityConfiguration:SignInRequestsPerMinute"] = "10000",
        };

        /// <summary>
        /// A second Api host on its own new database on the run's container, for tests that need another environment
        /// or other settings (spec #44, NFR-311). It starts when a test first reads its <c>Services</c> or creates a
        /// client, and the run disposes it. <paramref name="configure"/> changes <see cref="DefaultSettings"/>; a
        /// removed entry is not set at all. With <paramref name="databaseName"/>, the host uses that database instead,
        /// as a restarted Api would. With a <paramref name="clock"/>, the host reads time from it. Test classes that call
        /// this belong to <see cref="SeparateHosts"/>.
        /// </summary>
        public HarmonyApiFactory CreateFactory(
            string environmentName,
            Action<Dictionary<string, string?>>? configure = null,
            string? databaseName = null,
            TimeProvider? clock = null)
        {
            var settings = DefaultSettings();
            configure?.Invoke(settings);
            var connectionString = databaseName is null
                ? NewDatabaseConnectionString()
                : new NpgsqlConnectionStringBuilder(Started(container).GetConnectionString()) { Database = databaseName }.ConnectionString;
            var extra = new HarmonyApiFactory(connectionString, settings, environmentName, clock);
            lock (extraFactories)
            {
                extraFactories.Add(extra);
            }

            return extra;
        }

        /// <summary>Whether <paramref name="name"/> exists on the run's container: a host that stopped early made none.</summary>
        public async Task<bool> DatabaseExistsAsync(string name)
        {
            await using var connection = new NpgsqlConnection(Started(container).GetConnectionString());
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand("SELECT 1 FROM pg_database WHERE datname = @name", connection);
            command.Parameters.AddWithValue("name", name);
            return await command.ExecuteScalarAsync() is not null;
        }

        public ValueTask DisposeAsync() => RunAllAsync(
            async () =>
            {
                foreach (var extra in extraFactories)
                {
                    await extra.DisposeAsync();
                }

                if (factory is not null)
                {
                    await factory.DisposeAsync();
                }
            },
            () =>
            {
                if (previousDirectory is not null)
                {
                    Directory.SetCurrentDirectory(previousDirectory);
                }

                return ValueTask.CompletedTask;
            },
            () =>
            {
                if (folder is not null && Directory.Exists(folder))
                {
                    Directory.Delete(folder, recursive: true);
                }

                return ValueTask.CompletedTask;
            },
            async () =>
            {
                if (container is not null)
                {
                    await container.DisposeAsync();
                }
            });

        /// <summary>
        /// Runs every cleanup step, even after one throws (a locked file on Windows must not leave the container or the
        /// current directory behind), then rethrows: the one exception as it was, or several as an AggregateException.
        /// </summary>
        internal static async ValueTask RunAllAsync(params Func<ValueTask>[] steps)
        {
            var failures = new List<Exception>();
            foreach (var step in steps)
            {
                try
                {
                    await step();
                }
                catch (Exception exception)
                {
                    failures.Add(exception);
                }
            }

            if (failures.Count == 1)
            {
                ExceptionDispatchInfo.Throw(failures[0]);
            }

            if (failures.Count > 1)
            {
                throw new AggregateException(failures);
            }
        }

        private async Task StartAsync()
        {
            container = await StartPostgreSqlAsync();

            folder = Path.Combine(Path.GetTempPath(), "h-api-" + Guid.NewGuid().ToString("N")[..8]);
            // No Files folder: the Api's startup creates it (#48).
            Directory.CreateDirectory(folder);
            previousDirectory = Directory.GetCurrentDirectory();
            Directory.SetCurrentDirectory(folder);

            signingKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
            factory = new HarmonyApiFactory(NewDatabaseConnectionString(), DefaultSettings());
            databaseName = factory.DatabaseName;

            // Services starts the server: Program runs to app.Run(), migrating and seeding the database on the way.
            await Task.Run(() => factory.Services);

            tokens = new TestTokens(signingKey);
            owner = await TestUsers.CreateAsync(factory.Services, "owner");
            nonMember = await TestUsers.CreateAsync(factory.Services, "nonmember");
            observer = await TestUsers.CreateAsync(factory.Services, "observer");
            boardMember = await TestUsers.CreateAsync(factory.Services, "boardmember");
            workspaceInsider = await TestUsers.CreateAsync(factory.Services, "insider");
            publicReader = await TestUsers.CreateAsync(factory.Services, "publicreader");
        }

        private string NewDatabaseConnectionString() =>
            new NpgsqlConnectionStringBuilder(Started(container).GetConnectionString())
            {
                Database = "h_" + Guid.NewGuid().ToString("N")[..8],
            }.ConnectionString;

        private T Started<T>(T? value)
            where T : class =>
            value ?? throw new InvalidOperationException("The test host has not started. Call GetAsync first.");
    }
}
