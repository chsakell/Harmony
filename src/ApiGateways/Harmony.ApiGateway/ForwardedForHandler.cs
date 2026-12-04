namespace Harmony.ApiGateway
{
    /// <summary>
    /// Appends the address the request came from to the downstream request's <c>X-Forwarded-For</c>, or creates the
    /// header, so the Api can rate-limit sign-ins per client (spec #44, FR-332). Ocelot's <c>{RemoteIpAddress}</c> header
    /// transform would replace the header instead. Named in the <c>/core</c> route's <c>DelegatingHandlers</c>.
    /// </summary>
    public sealed class ForwardedForHandler(IHttpContextAccessor httpContextAccessor) : DelegatingHandler
    {
        public const string HeaderName = "X-Forwarded-For";

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var address = httpContextAccessor.HttpContext?.Connection.RemoteIpAddress;
            if (address is not null)
            {
                var client = (address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address).ToString();
                var value = request.Headers.TryGetValues(HeaderName, out var existing)
                    ? string.Join(", ", existing.Append(client))
                    : client;
                request.Headers.Remove(HeaderName);
                request.Headers.TryAddWithoutValidation(HeaderName, value);
            }

            return base.SendAsync(request, cancellationToken);
        }
    }
}
