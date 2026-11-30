using Harmony.Application.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Polly;
using System.Reflection;
using static Harmony.Shared.Constants.Application.ApplicationConstants;


namespace Harmony.Application.Extensions
{
    public static class ServiceCollectionExtensions
    {
        public static void AddApplicationLayer(this IServiceCollection services)
        {
            services.AddAutoMapper(Assembly.GetExecutingAssembly());
            services.AddMediatR(cfg =>
            {
                cfg.RegisterServicesFromAssembly(Assembly.GetExecutingAssembly());

                // Checks declared requests before their handler runs (ADR 2026-11-30). Needs IResourceAccessService,
                // which the host registers.
                cfg.AddOpenBehavior(typeof(ResourceAuthorizationBehavior<,>));
            });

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