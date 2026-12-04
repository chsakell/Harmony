using Harmony.Application.Contracts.Messaging;
using Harmony.Application.Contracts.Repositories;
using Harmony.Infrastructure.IntegrationTests.Harness;
using Mediator;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;

namespace Harmony.Integrations.SourceControl.IntegrationTests.Harness
{
    /// <summary>
    /// Harmony.Integrations.SourceControl's own Program, run in memory. The dispatcher is replaced by
    /// <see cref="RecordingMediator"/>, so a test sees which commands a webhook delivery sends and controls how long
    /// they take, and the broker publisher by a substitute. Nothing connects to MongoDB or RabbitMQ. With a
    /// <paramref name="repository"/>, the host keeps its real dispatcher and that repository replaces MongoDB's, so a
    /// test can send requests to the real handlers (spec #46, FR-421).
    /// </summary>
    public sealed class SourceControlFactory(IReadOnlyDictionary<string, string?> settings, ISourceControlRepository? repository = null)
        : WebApplicationFactory<Program>
    {
        /// <summary>Not Development, so the deployed pipeline (exception handler, HSTS) applies.</summary>
        public const string EnvironmentName = "Testing";

        public const string WebhookSecretSetting = "GitHubConfiguration:WebhookSecret";
        public const string WebhookLockTimeoutSetting = "GitHubConfiguration:WebhookLockTimeout";

        private IServiceCollection? services;

        public RecordingMediator Mediator { get; } = new();

        /// <summary>The host's service registrations after the test overrides, for checks on what is registered.</summary>
        public IReadOnlyList<ServiceDescriptor> ServiceDescriptors =>
            services?.ToList() ?? throw new InvalidOperationException("The host has not been built.");

        /// <summary>A host whose webhook secret is <paramref name="secret"/>, or that has none when it is null.</summary>
        public static SourceControlFactory WithSecret(string? secret, TimeSpan? lockTimeout = null)
        {
            var settings = new Dictionary<string, string?> { [WebhookSecretSetting] = secret };

            if (lockTimeout is not null)
            {
                settings[WebhookLockTimeoutSetting] = lockTimeout.Value.ToString("c");
            }

            return new SourceControlFactory(settings);
        }

        /// <summary>A host with its real dispatcher, whose handlers use <paramref name="repository"/>.</summary>
        public static SourceControlFactory WithDispatcher(ISourceControlRepository repository) =>
            new(new Dictionary<string, string?> { [WebhookSecretSetting] = "test-webhook-secret" }, repository);

        public HttpClient CreateHttpsClient() =>
            CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseContentRoot(Path.Combine(RepositoryRoot.Path, "src", "Integrations", "Harmony.Integrations.SourceControl"));
            builder.UseEnvironment(EnvironmentName);
            builder.UseSetting("ElasticConfiguration:Uri", string.Empty);
            builder.UseSetting("OTEL_EXPORTER_OTLP_ENDPOINT", string.Empty);

            foreach (var (key, value) in settings)
            {
                // An empty value stands for "not configured"; appsettings.json has no webhook secret.
                builder.UseSetting(key, value ?? string.Empty);
            }

            builder.ConfigureTestServices(testServices =>
            {
                if (repository is null)
                {
                    testServices.RemoveAll<IMediator>();
                    testServices.AddSingleton(Mediator.Mediator);
                }
                else
                {
                    testServices.RemoveAll<ISourceControlRepository>();
                    testServices.AddSingleton(repository);
                }

                testServices.RemoveAll<INotificationsPublisher>();
                testServices.AddSingleton(Substitute.For<INotificationsPublisher>());

                services = testServices;
            });
        }
    }
}
