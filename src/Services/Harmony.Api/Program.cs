using Microsoft.Extensions.FileProviders;
using Harmony.Application.Authorization;
using Harmony.Application.Extensions;
using Harmony.Infrastructure.Extensions;
using Harmony.Application.Enums;
using Harmony.Api.Extensions;
using Harmony.Api.Filters;
using Harmony.Api.Services.gRPC;
using Harmony.Application.Configurations;
using Harmony.Logging;
using Mediator;
using Serilog;
using Harmony.Persistence.DbContext;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using System.Text.Json.Serialization;
using Harmony.Caching.Extensions;
using Harmony.Integrations.SourceControl.Protos;
using Microsoft.Extensions.DependencyInjection.Extensions;


Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateLogger();

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

// writeToProviders: Serilog events also flow to the OpenTelemetry logger (Aspire dashboard / OTLP)
// preserveStaticLogger: the host keeps its own logger instead of writing through the static Log.Logger, so a second
// host in the same process (the Api tests start several) neither takes over nor, when disposed, silences its logs.
builder.Host.UseSerilog(SeriLogger.Configure, preserveStaticLogger: true, writeToProviders: true);

// Add services to the container.
builder.Services.AddLocalization(options =>
{
    options.ResourcesPath = "Resources";
});


builder.Services.AddRetryPolicies();
builder.Services.AddEndpointConfiguration(builder.Configuration);

var endpointConfiguration =
    builder.Configuration.GetSection(nameof(AppEndpointConfiguration))
    .Get<AppEndpointConfiguration>();

builder.Services.AddCors(
    options => options.AddPolicy(
        "wasm",
        policy => policy.WithOrigins(endpointConfiguration.FrontendUrl)
            .AllowAnyMethod()
            .SetIsOriginAllowed(pol => true)
            .AllowAnyHeader()
            .AllowCredentials()));

builder.Services.AddControllersWithViews(options => options.Filters.Add<AccessRefusalFilter>())
    .AddJsonOptions(x => x.JsonSerializerOptions.ReferenceHandler = ReferenceHandler.IgnoreCycles);
builder.Services.AddRazorPages();
builder.Services.AddDatabase(builder.Configuration);
builder.Services.AddCurrentUserService();

builder.Services.AddEndpointsApiExplorer();
builder.Services.RegisterSwagger();
builder.Services.AddSqlServerRepositories();
builder.Services.AddIdentityServices();
builder.Services.AddApplicationSettings(builder.Configuration);
builder.Services.AddIdentitySettings(builder.Configuration);
builder.Services.AddJwtAuthentication();
builder.Services.AddSignInProtection();

builder.Services.AddSignalR();
builder.Services.AddClientNotificationService();
builder.Services.AddApplicationLayer();

// The dispatcher is generated at compile time over Application's requests and handlers (spec #46). Scoped, so each
// handler and the authorization step get the request's own services (FR-428); the step is the only pipeline step
// (ADR 2026-11-30).
builder.Services.AddMediator((MediatorOptions options) =>
{
    options.Assemblies = [typeof(IResourceRequest)];
    options.ServiceLifetime = ServiceLifetime.Scoped;
    options.GenerateTypesAsInternal = true;
    options.PipelineBehaviors = [typeof(ResourceAuthorizationBehavior<,>)];
});

builder.Services.AddApplicationServices();
// Sessions, lockout and the sign-in rate limit read time from here, so tests can move the clock (spec #44).
builder.Services.TryAddSingleton(TimeProvider.System);
builder.Services.AddMessaging(builder.Configuration);

// gRPC services
builder.Services.AddGrpc();
builder.Services.AddGrpcClient<SourceControlService.SourceControlServiceClient>((services, options) =>
{
    options.Address = new Uri(endpointConfiguration.SourceControlEndpoint);
}).ConfigurePrimaryHttpMessageHandler(() =>
{
    var handler = new HttpClientHandler
    {
        ServerCertificateCustomValidationCallback =
                    HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
    };
    return handler;
});

// Configure your Search Engine
builder.Services.AddSearching(SearchEngine.Database, builder.Configuration);
builder.Services.AddMemoryCache();

builder.Services.AddCaching(builder.Configuration);

builder.Services.AddHealthChecks()
     .AddDbContextCheck<HarmonyContext>("database", tags: ["ready"]);

var app = builder.Build();

// Before migrations and before listening: a bad identity setting stops the Api here (spec #44).
app.ValidateIdentitySettings();

// First, so everything after it, the sign-in rate limit included, sees the client address (spec #44, FR-331).
app.UseForwardedHeaders();

app.UseCors("wasm");

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseWebAssemblyDebugging();

    // The API explorer, in Development only. It runs before routing, so that the login-required default (the
    // fallback policy), which also covers requests that match no endpoint, does not hide it.
    app.ConfigureSwagger();
}
else
{
    app.UseExceptionHandler("/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseStaticFiles();
// UploadService saves uploads under the same folder. A fresh clone or a container has none yet, and
// PhysicalFileProvider throws for a folder that does not exist (#48).
var filesFolder = Directory.CreateDirectory(Path.Combine(Directory.GetCurrentDirectory(), "Files")).FullName;
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(filesFolder),
    RequestPath = new PathString("/Files")
});

app.UseRouting();

// Probes from Aspire, Compose and Kubernetes send no token.
app.MapHealthChecks("/healthz/ready", new HealthCheckOptions
{
    Predicate = healthCheck => healthCheck.Tags.Contains("ready")
}).AllowAnonymous();

app.MapHealthChecks("/healthz/live", new HealthCheckOptions
{
    Predicate = _ => false
}).AllowAnonymous();

app.UseAuthentication();
app.UseAuthorization();

// Automations and Notifications call these without a login. R-09 adds service authentication and removes the markers.
app.MapGrpcService<CardService>().AllowAnonymous();
app.MapGrpcService<UserCardService>().AllowAnonymous();
app.MapGrpcService<BoardService>().AllowAnonymous();
app.MapGrpcService<WorkspaceService>().AllowAnonymous();
app.MapGrpcService<UserService>().AllowAnonymous();
app.MapGrpcService<UserNotificationService>().AllowAnonymous();

app.UseEndpoints();
await app.InitializeDatabase(builder.Configuration);

app.Run();
