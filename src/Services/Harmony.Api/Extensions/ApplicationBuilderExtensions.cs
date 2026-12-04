using Harmony.Api.Extensions;
using Harmony.Application.Configurations;
using Harmony.Application.Contracts.Persistence;
using Harmony.Application.Contracts.Services.Identity;
using Harmony.Persistence.DbContext;
using Harmony.Shared.Constants.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Harmony.Api.Extensions
{
    /// <summary>
    /// App builder extensions
    /// </summary>
    internal static class ApplicationBuilderExtensions
    {
        /// <summary>The log category of the Api's startup checks.</summary>
        internal const string StartupLogCategory = "Harmony.Api.Startup";

        /// <summary>The key setting before #44, which the Api ignores (FR-309).</summary>
        private const string LegacySecretSetting = "AppConfiguration:Secret";

        internal static void ConfigureSwagger(this IApplicationBuilder app)
        {
            app.UseSwagger();
            app.UseSwaggerUI(options =>
            {
                options.SwaggerEndpoint("/swagger/v1/swagger.json", typeof(Program).Assembly.GetName().Name);
                options.RoutePrefix = "swagger";
                options.DisplayRequestDuration();
            });
        }

        /// <summary>
        /// Reads the identity and initial-administrator settings once, right after the app is built, so a bad value
        /// stops the Api before it migrates the database or listens (spec #44, FR-301, FR-302, FR-352, FR-354,
        /// FR-315). The failures name settings,
        /// never values; they are logged at Critical (NFR-308) and the exception is rethrown, so the process exits.
        /// It then creates the signing key, so a random Development key is announced at startup (FR-303), and names
        /// an ignored <c>AppConfiguration:Secret</c> (FR-309).
        /// </summary>
        internal static void ValidateIdentitySettings(this WebApplication app)
        {
            var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(StartupLogCategory);
            try
            {
                _ = app.Services.GetRequiredService<IOptions<IdentityConfiguration>>().Value;
                _ = app.Services.GetRequiredService<IOptions<InitialAdministratorConfiguration>>().Value;
            }
            catch (OptionsValidationException exception)
            {
                logger.LogCritical("The Api cannot start because of its settings: {Failures}", string.Join(" ", exception.Failures));
                throw;
            }

            _ = app.Services.GetRequiredService<ISigningKeyProvider>().Key;

            if (!string.IsNullOrEmpty(app.Configuration[LegacySecretSetting]))
            {
                logger.LogWarning("{LegacySetting} is set and ignored: the Api signs tokens with {Setting}. Remove the old setting.",
                    LegacySecretSetting, $"{IdentityConfiguration.SectionName}:{nameof(IdentityConfiguration.SigningKey)}");
            }
        }

        internal static async Task<IApplicationBuilder> InitializeDatabase(this IApplicationBuilder app, IConfiguration _configuration)
        {
            using var serviceScope = app.ApplicationServices.CreateScope();

            var harmonyContext = serviceScope.ServiceProvider.GetRequiredService<HarmonyContext>();

            harmonyContext.Database.Migrate();
            await harmonyContext.Database.EnsureCreatedAsync();

            var initializers = serviceScope.ServiceProvider.GetServices<IDatabaseSeeder>();

            foreach (var initializer in initializers.OrderBy(init => init.Order))
            {
                await initializer.Initialize();
            }

            return app;
        }

        internal static IApplicationBuilder UseEndpoints(this IApplicationBuilder app)
            => app.UseEndpoints(endpoints =>
            {
                endpoints.MapRazorPages();
                endpoints.MapControllers();
                endpoints.MapFallbackToFile("index.html");
            });
    }
}
