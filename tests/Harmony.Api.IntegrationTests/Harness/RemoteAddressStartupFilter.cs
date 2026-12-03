using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;

namespace Harmony.Api.IntegrationTests.Harness
{
    /// <summary>
    /// Gives a request the connection address named in <see cref="HeaderName"/>, before any of the Api's middleware,
    /// because the in-memory server has none (spec #44, FR-330, FR-331). Test-only; a request without the header keeps
    /// the server's (null) address.
    /// </summary>
    public sealed class RemoteAddressStartupFilter : IStartupFilter
    {
        public const string HeaderName = "X-Test-Remote-Address";

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                if (context.Request.Headers.TryGetValue(HeaderName, out var value) && IPAddress.TryParse(value, out var address))
                {
                    context.Connection.RemoteIpAddress = address;
                }

                return nextMiddleware(context);
            });
            next(app);
        };
    }
}
