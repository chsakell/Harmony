using Harmony.Application.Authorization;
using Harmony.Application.Contracts.Services;
using Harmony.Application.Extensions;
using Mediator;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using NSubstitute;

namespace Harmony.Application.UnitTests.Dispatch
{
    /// <summary>
    /// A dispatcher generated with the Api's settings (scoped, the real <see cref="ResourceAuthorizationBehavior{TMessage, TResponse}"/>
    /// as its only pipeline step) over the probe requests of this assembly. <c>AddApplicationLayer</c> registers the step's own services, as in the Api; the authorizer, the current user and the localizer are
    /// substitutes.
    /// </summary>
    public sealed class ProbeDispatcher : IDisposable
    {
        private readonly ServiceProvider provider;

        public ProbeDispatcher()
        {
            var localizer = Substitute.For<IStringLocalizer<AccessMessages>>();
            localizer[Arg.Any<string>()].Returns(call => new LocalizedString(call.Arg<string>(), call.Arg<string>()));

            var services = new ServiceCollection();
            services.AddApplicationLayer();
            services.RemoveAll<IResourceAuthorizer>();
            services.AddSingleton(Authorizer);
            services.AddSingleton(localizer);
            services.AddSingleton(Log);
            services.AddScoped(_ => Substitute.For<ICurrentUserService>());
            services.AddScoped<ProbeScopedService>();
            AddDispatcher(services);

            provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        }

        /// <summary>Answers the step's access checks; every check is recorded in <see cref="Log"/>.</summary>
        public IResourceAuthorizer Authorizer { get; } = Substitute.For<IResourceAuthorizer>();

        public ProbeLog Log { get; } = new();

        /// <summary>Every access check gets <paramref name="decision"/>.</summary>
        public void Decide(AccessDecision decision) =>
            Authorizer.AuthorizeAsync(Arg.Any<IResourceRequest>(), Arg.Any<string>()).Returns(call =>
            {
                Log.Authorized(((DeclaredProbe)call.Arg<IResourceRequest>()).Label);
                return decision;
            });

        /// <summary>A request scope of the user <paramref name="userId"/>, as one HTTP request in the Api.</summary>
        public IServiceScope BeginScope(string userId)
        {
            var scope = provider.CreateScope();
            scope.ServiceProvider.GetRequiredService<ICurrentUserService>().UserId.Returns(userId);
            return scope;
        }

        public void Dispose() => provider.Dispose();

        /// <summary>The options of <c>AddMediator</c> in Harmony.Api's Program.cs, over this assembly.</summary>
        private static void AddDispatcher(IServiceCollection services) =>
            services.AddMediator((MediatorOptions options) =>
            {
                options.Assemblies = [typeof(DeclaredProbe)];
                options.ServiceLifetime = ServiceLifetime.Scoped;
                options.GenerateTypesAsInternal = true;
                options.PipelineBehaviors = [typeof(ResourceAuthorizationBehavior<,>)];
            });
    }
}
