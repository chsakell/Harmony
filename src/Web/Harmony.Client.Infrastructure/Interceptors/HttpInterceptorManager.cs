using System.Net.Http.Headers;
using Harmony.Client.Infrastructure.Authentication;
using Harmony.Client.Infrastructure.Routes;
using Toolbelt.Blazor;

namespace Harmony.Client.Infrastructure.Interceptors
{
    /// <summary>
    /// Gives every request except sign-in and renewal a fresh access token before it is sent (spec #44, FR-358). The
    /// renewal, its retries and any sign-out are <see cref="ITokenRenewalCoordinator"/>'s.
    /// </summary>
    public class HttpInterceptorManager : IHttpInterceptorManager
    {
        private readonly HttpClientInterceptor _interceptor;
        private readonly ITokenRenewalCoordinator _renewal;

        public HttpInterceptorManager(HttpClientInterceptor interceptor, ITokenRenewalCoordinator renewal)
        {
            _interceptor = interceptor;
            _renewal = renewal;
        }

        public void RegisterEvent() => _interceptor.BeforeSendAsync += InterceptBeforeHttpAsync;

        public async Task InterceptBeforeHttpAsync(object sender, HttpClientInterceptorEventArgs e)
        {
            if (IsTokenRoute(e.Request.RequestUri))
            {
                return;
            }

            var token = await _renewal.EnsureFreshTokenAsync();
            if (!string.IsNullOrEmpty(token))
            {
                e.Request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }
        }

        public void DisposeEvent() => _interceptor.BeforeSendAsync -= InterceptBeforeHttpAsync;

        private static bool IsTokenRoute(Uri requestUri)
        {
            var path = requestUri.AbsolutePath.TrimEnd('/');
            return path.EndsWith("/" + TokenEndpoints.Get, StringComparison.OrdinalIgnoreCase)
                || path.EndsWith("/" + TokenEndpoints.Refresh, StringComparison.OrdinalIgnoreCase);
        }
    }
}
