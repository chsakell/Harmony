using System.Net.Http.Headers;
using Harmony.Application.Contracts.Messaging;
using Harmony.Infrastructure.IntegrationTests.Harness;
using Harmony.Integrations.SourceControl.Protos;
using Harmony.Persistence.DbContext;
using Harmony.Persistence.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace Harmony.Api.IntegrationTests.Harness
{
    /// <summary>
    /// Harmony.Api's own Program, run in memory. It differs from a deployed Api only by the overrides in NFR-003.
    /// They are host settings (<c>UseSetting</c>) because Program reads the provider, the connection string and the
    /// endpoints from builder.Configuration before Build(), when only host settings are visible.
    /// <paramref name="settings"/> are applied after the harness's own, so a test can change any of them (spec #44,
    /// NFR-311); a null value clears a setting. With a <paramref name="clock"/>, the host reads time from it instead of
    /// the system clock.
    /// </summary>
    public sealed class HarmonyApiFactory(
        string connectionString,
        IReadOnlyDictionary<string, string?> settings,
        string environmentName = HarmonyApiFactory.EnvironmentName,
        TimeProvider? clock = null) : WebApplicationFactory<Program>
    {
        /// <summary>Not Development, so the deployed pipeline (exception handler, HSTS) applies.</summary>
        public const string EnvironmentName = "Testing";

        private IServiceCollection? services;

        /// <summary>This host's own database on the run's container.</summary>
        public string DatabaseName { get; } = new Npgsql.NpgsqlConnectionStringBuilder(connectionString).Database!;

        /// <summary>Stands in for the RabbitMQ publisher (FR-006).</summary>
        public RecordingNotificationsPublisher Publisher { get; } = new();

        /// <summary>Stands in for the SourceControl gRPC client (FR-006); nothing in the Api calls it today.</summary>
        public SourceControlService.SourceControlServiceClient SourceControlClient { get; } =
            Substitute.For<SourceControlService.SourceControlServiceClient>();

        /// <summary>Records which endpoint routing selected for each matrix request (FR-015).</summary>
        public RequestRecorder Recorder { get; } = new();

        /// <summary>Keeps every log entry the host writes (spec #27, NFR-206); test-only, like the stand-ins.</summary>
        public CapturedLogs Logs { get; } = new();

        /// <summary>Counts the database commands of a block of test code (spec #27, NFR-203); test-only.</summary>
        public CommandCounter Commands { get; } = new();

        /// <summary>Counts password-hash verifications by password (spec #44, NFR-304); test-only.</summary>
        public PasswordHashCounter PasswordHashes { get; } = new();

        /// <summary>The host's service registrations after the test overrides, for checks on what is registered.</summary>
        public IReadOnlyList<ServiceDescriptor> ServiceDescriptors =>
            services?.ToList() ?? throw new InvalidOperationException("The host has not been built.");

        /// <summary>
        /// A client for this in-memory server, which it starts if needed. HTTPS base address and no redirects, so
        /// UseHttpsRedirection never answers in place of the endpoint. With a <paramref name="token"/>, every request
        /// carries it as a bearer token.
        /// </summary>
        public HttpClient CreateApiClient(string? token = null)
        {
            var client = CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"),
                AllowAutoRedirect = false,
            });

            if (token is not null)
            {
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }

            return client;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            // WebApplicationFactory looks for MvcTestingAppManifest.json in the current directory, which the harness
            // has moved to the run's temporary folder, so the content root is given explicitly.
            builder.UseContentRoot(Path.Combine(RepositoryRoot.Path, "src", "Services", "Harmony.Api"));
            builder.UseEnvironment(environmentName);
            builder.UseSetting("ConnectionStrings:HarmonyConnection", connectionString);
            builder.UseSetting("DatabaseProvider", "PostgreSQL");
            builder.UseSetting("ElasticConfiguration:Uri", string.Empty);
            builder.UseSetting("CacheProvider", "InMemory");
            builder.UseSetting("OTEL_EXPORTER_OTLP_ENDPOINT", string.Empty);
            foreach (var (key, value) in settings)
            {
                builder.UseSetting(key, value);
            }

            builder.ConfigureTestServices(testServices =>
            {
                testServices.RemoveAll<INotificationsPublisher>();
                testServices.AddSingleton<INotificationsPublisher>(Publisher);
                testServices.RemoveAll<SourceControlService.SourceControlServiceClient>();
                testServices.AddSingleton(SourceControlClient);
                testServices.AddSingleton<IStartupFilter>(Recorder);
                testServices.AddSingleton<IStartupFilter, RemoteAddressStartupFilter>();
                testServices.AddSingleton<ILoggerProvider>(Logs);
                testServices.ConfigureDbContext<HarmonyContext>(options => options.AddInterceptors(Commands));
                testServices.RemoveAll<IPasswordHasher<HarmonyUser>>();
                testServices.AddSingleton(PasswordHashes);
                testServices.AddScoped<IPasswordHasher<HarmonyUser>, PasswordHashCounter.CountingHasher>();
                if (clock is not null)
                {
                    testServices.RemoveAll<TimeProvider>();
                    testServices.AddSingleton(clock);
                }

                services = testServices;
            });
        }
    }
}
