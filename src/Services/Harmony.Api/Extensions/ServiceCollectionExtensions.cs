using Algolia.Search.Clients;
using Harmony.Api.Identity;
using Harmony.Api.Services;
using Harmony.Application.Configurations;
using Harmony.Application.Constants;
using Harmony.Application.Contracts.Messaging;
using Harmony.Application.Contracts.Persistence;
using Harmony.Application.Contracts.Services;
using Harmony.Application.Contracts.Services.Account;
using Harmony.Application.Contracts.Services.Authorization;
using Harmony.Application.Contracts.Services.Caching;
using Harmony.Application.Contracts.Services.Identity;
using Harmony.Application.Contracts.Services.Management;
using Harmony.Application.Contracts.Services.Search;
using Harmony.Application.Enums;
using Harmony.Infrastructure.Seed;
using Harmony.Infrastructure.Services;
using Harmony.Infrastructure.Services.Authorization;
using Harmony.Infrastructure.Services.Identity;
using Harmony.Infrastructure.Services.Identity.Options;
using Harmony.Infrastructure.Services.Management;
using Harmony.Infrastructure.Services.Search;
using Harmony.Messaging;
using Harmony.Persistence.DbContext;
using Harmony.Persistence.Identity;
using Harmony.Shared.Constants.Application;
using Harmony.Shared.Constants.Permission;
using Harmony.Shared.Wrapper;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Net.Http.Headers;
using Microsoft.OpenApi;
using System.Net;
using System.Reflection;
using System.Security.Claims;
using System.Text.Json;

namespace Harmony.Api.Extensions
{
    /// <summary>
    /// Extension class to register services per category
    /// </summary>
    public static class ServiceCollectionExtensions
    {
        internal static IServiceCollection AddApplicationSettings(
           this IServiceCollection services,
           IConfiguration configuration)
            => services.Configure<AppConfiguration>(configuration.GetSection(nameof(AppConfiguration)));

        /// <summary>
        /// Binds <see cref="IdentityConfiguration"/> and <see cref="InitialAdministratorConfiguration"/> with their
        /// startup checks (spec #44). <c>ValidateIdentitySettings</c> runs the checks right after the app is built.
        /// </summary>
        internal static IServiceCollection AddIdentitySettings(this IServiceCollection services, IConfiguration configuration)
        {
            services.AddOptions<IdentityConfiguration>().Bind(configuration.GetSection(IdentityConfiguration.SectionName));
            services.AddSingleton<IValidateOptions<IdentityConfiguration>, IdentityConfigurationValidator>();
            services.AddOptions<InitialAdministratorConfiguration>()
                .Bind(configuration.GetSection(InitialAdministratorConfiguration.SectionName));
            services.AddSingleton<IValidateOptions<InitialAdministratorConfiguration>, InitialAdministratorValidator>();

            return services;
        }

        /// <summary>
        /// The sign-in rate limit and the client address it counts by (spec #44, FR-330, FR-331). The address comes
        /// from <c>X-Forwarded-For</c> only through proxies in <c>IdentityConfiguration:TrustedProxies</c>, or, when
        /// that is empty, through the loopback addresses.
        /// </summary>
        internal static IServiceCollection AddSignInProtection(this IServiceCollection services)
        {
            services.AddSingleton<SignInRateLimiter>();
            services.AddScoped<SignInRateLimitFilter>();
            services.AddOptions<ForwardedHeadersOptions>()
                .Configure<IOptions<IdentityConfiguration>>((options, identity) =>
                {
                    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor;
                    options.ForwardLimit = null;
                    options.KnownProxies.Clear();
                    options.KnownIPNetworks.Clear();

                    var proxies = identity.Value.TrustedProxies is { Length: > 0 } configured
                        ? configured
                        : ["127.0.0.0/8", "::1/128"];
                    foreach (var proxy in proxies)
                    {
                        if (IdentityConfigurationValidator.TryParseNetwork(proxy, out var network))
                        {
                            options.KnownIPNetworks.Add(network);
                        }
                    }
                });

            return services;
        }

        internal static IServiceCollection AddEndpointConfiguration(this IServiceCollection services,
           IConfiguration configuration)
        {
            var endpointConfiguration = configuration
                .GetSection(nameof(AppEndpointConfiguration));

            services.Configure<AppEndpointConfiguration>(endpointConfiguration);

            return services;
        }

        internal static IServiceCollection AddApplicationServices(this IServiceCollection services)
        {
            services.AddScoped<IRoleClaimService, RoleClaimService>();
            services.AddScoped<ITokenService, IdentityService>();
            services.AddScoped<IUserSessionService, UserSessionService>();
            services.AddScoped<SignInLockout>();
            services.AddScoped<IRoleService, RoleService>();
            services.AddScoped<IAccountService, AccountService>();
            services.AddScoped<IUserService, UserService>();
            services.AddScoped<IUploadService, UploadService>();
            services.AddScoped<ICardService, CardService>();
            services.AddScoped<IListService, ListService>();
            services.AddScoped<ICardActivityService, CardActivityService>();
            services.AddScoped<IBoardService, BoardService>();
            services.AddScoped<IResourceAccessService, ResourceAccessService>();
            services.AddScoped<IMemberSearchService, MemberSearchService>();
            services.AddScoped<ICommentService, CommentService>();
            services.AddScoped<ISprintService, SprintService>();
            services.AddScoped<ILinkService, LinkService>();

            services.AddSingleton<ICardSummaryService, CardSummaryService>();
            return services;
        }

        internal static IServiceCollection AddHttpClients(this IServiceCollection services, IConfiguration configuration)
        {
            services.AddHttpClient(EndpointConstants.Automation, (provider, httpClient) =>
            {
                var endpointConfiguration = provider.GetService<IOptions<AppEndpointConfiguration>>();
                var automationEndpoint = endpointConfiguration.Value.AutomationEndpoint;

                httpClient.BaseAddress = new Uri(automationEndpoint);

                httpClient.DefaultRequestHeaders.Add(HeaderNames.Accept, "application/json");
            });

            return services;
        }

        internal static IServiceCollection AddMessaging(this IServiceCollection services, IConfiguration configuration)
        {
            services.Configure<BrokerConfiguration>(configuration.GetSection("BrokerConfiguration"));

            services.AddSingleton<INotificationsPublisher, RabbitMQNotificationPublisher>();

            return services;
        }

        internal static IServiceCollection AddSearching(this IServiceCollection services,
            SearchEngine engine, IConfiguration configuration)
        {
            if (engine == SearchEngine.Database)
            {
                services.AddScoped<ISearchService, DatabaseSearchService>();
            }
            else if (engine == SearchEngine.Algolia)
            {
                var applicationId = configuration["AlgoliaConfiguration:ApplicationId"];
                var apiKey = configuration["AlgoliaConfiguration:ApiKey"];

                services.AddSingleton<ISearchClient>(new SearchClient(applicationId, apiKey));
                services.AddScoped<ISearchService, AlgoliaSearchService>();
            }

            return services;
        }

        /// <summary>
        /// ASP.NET Identity. The password rules are <see cref="HarmonyPasswordValidator"/>'s (spec #44, FR-337, FR-338,
        /// FR-357); Identity's own length rule is 1, so a short password gets one message, not two.
        /// </summary>
        internal static IServiceCollection AddIdentityServices(this IServiceCollection services)
        {
            services
                .AddIdentity<HarmonyUser, HarmonyRole>(options =>
                {
                    options.Password.RequiredLength = 1;
                    options.Password.RequireDigit = false;
                    options.Password.RequireLowercase = false;
                    options.Password.RequireNonAlphanumeric = false;
                    options.Password.RequireUppercase = false;
                    options.User.RequireUniqueEmail = true;
                })
                .AddEntityFrameworkStores<HarmonyContext>()
                .AddDefaultTokenProviders()
                .AddPasswordValidator<HarmonyPasswordValidator>();

            return services;
        }

        /// <summary>
        /// The bearer check (spec #44, FR-305 to FR-307, FR-353). A refused token only fails authentication: an
        /// anonymous endpoint then runs as anonymous, and an endpoint that requires login gets one 401 from
        /// <c>OnChallenge</c>, "The Token is expired." for a token that is valid but expired and "You are not
        /// Authorized." for anything else. No exception text reaches the response.
        /// </summary>
        internal static IServiceCollection AddJwtAuthentication(this IServiceCollection services)
        {
            services.AddSingleton<ISigningKeyProvider, SigningKeyProvider>();

            services
                .AddAuthentication(authentication =>
                {
                    authentication.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                    authentication.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
                })
                .AddJwtBearer(bearer =>
                {
                    bearer.RequireHttpsMetadata = false;
                    bearer.SaveToken = true;

                    bearer.Events = new JwtBearerEvents
                    {
                        OnMessageReceived = context =>
                        {
                            var accessToken = context.Request.Query["access_token"];

                            // If the request is for our hub...
                            var path = context.HttpContext.Request.Path;
                            if (!string.IsNullOrEmpty(accessToken) &&
                                path.StartsWithSegments(ApplicationConstants.SignalR.HubUrl))
                            {
                                // Read the token out of the query string
                                context.Token = accessToken;
                            }
                            return Task.CompletedTask;
                        },
                        OnChallenge = async context =>
                        {
                            context.HandleResponse();
                            if (!context.Response.HasStarted)
                            {
                                var message = await BearerChallenge.MessageAsync(context);
                                context.Response.StatusCode = (int)HttpStatusCode.Unauthorized;
                                context.Response.ContentType = "application/json";
                                await context.Response.WriteAsync(JsonSerializer.Serialize(Result.Fail(message)));
                            }
                        },
                        OnForbidden = context =>
                        {
                            context.Response.StatusCode = (int)HttpStatusCode.Forbidden;
                            context.Response.ContentType = "application/json";
                            var result = JsonSerializer.Serialize(Result.Fail("You are not authorized to access this resource."));
                            return context.Response.WriteAsync(result);
                        },
                    };
                });

            services
                .AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
                .Configure<ISigningKeyProvider, IOptions<IdentityConfiguration>>((bearer, keys, identity) =>
                    bearer.TokenValidationParameters = TokenValidation.Create(keys.Key, identity.Value, validateLifetime: true));

            services.AddAuthorization(options =>
            {
                // Login-required default: every endpoint needs an authenticated user unless it is marked anonymous
                // where it is declared or mapped (ADR 2026-11-27-api-authorization-model, rules 1-2).
                options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();

                // Here I stored necessary permissions/roles in a constant
                foreach (var prop in typeof(Permissions).GetNestedTypes().SelectMany(c => c.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)))
                {
                    var propertyValue = prop.GetValue(null);
                    if (propertyValue is not null)
                    {
                        options.AddPolicy(propertyValue.ToString(), policy => policy.RequireClaim(ApplicationClaimTypes.Permission, propertyValue.ToString()));
                    }
                }
            });
            return services;
        }

        internal static IServiceCollection AddDatabase(
            this IServiceCollection services,
            IConfiguration configuration)
        {
            var provider = (configuration.GetValue("DatabaseProvider", "SqlServer")).ToLower();

            return provider switch
            {
                "sqlserver" => AddSqlServerDatabase(services, configuration),
                "postgresql" => AddPostgreDatabase(services, configuration),
                _ => throw new Exception($"Unsupported provider: {provider}")
            };
        }

        internal static IServiceCollection AddSqlServerDatabase(
            this IServiceCollection services,
            IConfiguration configuration)
            => services
                .AddDbContext<HarmonyContext>((provider, options) =>
                {
                    options.UseSqlServer(configuration.GetConnectionString("HarmonyConnection"),
                        options => options.MigrationsAssembly("Harmony.Persistence.Migrations.SqlServer"));

                    options.LogTo(s => System.Diagnostics.Debug.WriteLine(s));
                    options.EnableDetailedErrors(true);
                    options.EnableSensitiveDataLogging(SensitiveDataLogging(provider));
                })
                .AddSeeders();

        /// <summary>
        /// SQL parameter values in the logs only in Development: elsewhere they would log the email submitted at
        /// sign-in and other personal data (spec #44, NFR-303).
        /// </summary>
        private static bool SensitiveDataLogging(IServiceProvider provider) =>
            provider.GetRequiredService<IHostEnvironment>().IsDevelopment();

        /// <summary>The startup seeders, run in <see cref="IDatabaseSeeder.Order"/> (spec #44, FR-310 to FR-317).</summary>
        private static IServiceCollection AddSeeders(this IServiceCollection services)
            => services
                .AddScoped<IDatabaseSeeder, DatabaseRolesSeeder>()
                .AddScoped<IDatabaseSeeder, DemoAccountsSeeder>()
                .AddScoped<IDatabaseSeeder, InitialAdministratorSeeder>()
                .AddScoped<IDatabaseSeeder, DatabaseUsersSeeder>()
                .AddScoped<IDatabaseSeeder, DatabaseWorkspaceSeeder>()
                .AddScoped<IDatabaseSeeder, ExpiredSessionCleanup>();

        internal static IServiceCollection AddPostgreDatabase(
            this IServiceCollection services,
            IConfiguration configuration)
        {
            AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
            return services
                        .AddDbContext<HarmonyContext>((provider, options) =>
                        {
                            options.UseNpgsql(configuration
                                .GetConnectionString("HarmonyConnection"),
                                options => options.MigrationsAssembly("Harmony.Persistence.Migrations.PostgreSql"));

                            options.LogTo(s => System.Diagnostics.Debug.WriteLine(s));
                            options.EnableDetailedErrors(true);
                            options.EnableSensitiveDataLogging(SensitiveDataLogging(provider));
                        })
                        .AddSeeders();
        }

        internal static IServiceCollection AddCurrentUserService(this IServiceCollection services)
        {
            services.AddHttpContextAccessor();
            services.AddScoped<ICurrentUserService, CurrentUserService>();
            return services;
        }

        internal static IServiceCollection AddClientNotificationService(this IServiceCollection services)
        {
            services.AddHttpContextAccessor();

            return services;
        }

        internal static void RegisterSwagger(this IServiceCollection services)
        {
            services.AddSwaggerGen(async c =>
            {
                c.SwaggerDoc("v1", new OpenApiInfo
                {
                    Version = "v1",
                    Title = "Harmony"
                });

                c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
                {
                    Name = "Authorization",
                    In = ParameterLocation.Header,
                    Type = SecuritySchemeType.ApiKey,
                    Scheme = "Bearer",
                    BearerFormat = "JWT",
                    Description = "Input your Bearer token in this format - Bearer {your token here} to access this API"//localizer["Input your Bearer token in this format - Bearer {your token here} to access this API"],
                });
                c.AddSecurityRequirement(document => new OpenApiSecurityRequirement
                {
                    [new OpenApiSecuritySchemeReference("Bearer", document)] = new List<string>()
                });
            });
        }
    }
}
