using Harmony.Application.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Polly;
using static Harmony.Shared.Constants.Application.ApplicationConstants;


namespace Harmony.Application.Extensions
{
    public static class ServiceCollectionExtensions
    {
        /// <summary>
        /// The services of the authorization step (ADR 2026-11-30). The dispatcher is generated at compile time, so the
        /// host registers it with its own <c>AddMediator</c> call, which also adds the step (spec #46).
        /// </summary>
        public static void AddApplicationLayer(this IServiceCollection services)
        {
            services.AddScoped<ResourceAuthorizationContext>();
            services.AddScoped<IResourceAuthorizer, ResourceAuthorizer>();
        }

        public static void AddRetryPolicies(this IServiceCollection services)
        {
            services.AddResiliencePipeline(HarmonyRetryPolicy.WaitAndRetry, builder =>
            {
                builder.AddRetry(new()
                {
                    ShouldHandle = new Polly.PredicateBuilder().Handle<Exception>(),
                    BackoffType = DelayBackoffType.Exponential,
                    MaxRetryAttempts = 5,
                    Delay = TimeSpan.FromSeconds(2),
                    OnRetry = args =>
                    {
                        var exception = args.Outcome.Exception!;
                        return default;
                    }
                });
            });
        }
    }
}