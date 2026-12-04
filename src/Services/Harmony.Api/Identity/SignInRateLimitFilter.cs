using System.Globalization;
using System.Net;
using Harmony.Shared.Constants.Identity;
using Harmony.Shared.Wrapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Harmony.Api.Identity
{
    /// <summary>
    /// Refuses a sign-in over the client address's limit with 429 and <c>Retry-After</c>, before model binding and
    /// before any credential is checked or failure counted (spec #44, FR-330). The client address is the connection's
    /// address after the forwarded-headers middleware (FR-331); the in-memory test server has none, which is the
    /// address <c>unknown</c>.
    /// </summary>
    public sealed class SignInRateLimitFilter(SignInRateLimiter limiter, ILogger<SignInRateLimitFilter> logger) : IAsyncResourceFilter
    {
        public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
        {
            var clientAddress = ClientAddress(context.HttpContext.Connection.RemoteIpAddress);
            if (limiter.TryAcquire(clientAddress, out var retryAfter))
            {
                await next();
                return;
            }

            logger.LogInformation("Sign-in refused by the rate limit for the client address {ClientAddress}", clientAddress);
            var seconds = Math.Clamp((int)Math.Ceiling(retryAfter.TotalSeconds), 1, 60);
            context.HttpContext.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
            context.Result = new ObjectResult(await Result.FailAsync(IdentityMessages.TooManySignInAttempts))
            {
                StatusCode = StatusCodes.Status429TooManyRequests,
            };
        }

        private static string ClientAddress(IPAddress? address) => address switch
        {
            null => "unknown",
            { IsIPv4MappedToIPv6: true } => address.MapToIPv4().ToString(),
            _ => address.ToString(),
        };
    }
}
