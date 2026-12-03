using Harmony.Application.Configurations;
using Microsoft.Extensions.Options;

namespace Harmony.Api.Identity
{
    /// <summary>
    /// A fixed one-minute window of <c>IdentityConfiguration:SignInRequestsPerMinute</c> sign-in requests per client
    /// address, which starts at the address's first request (spec #44, FR-330). Ended windows are removed while
    /// requests arrive, at most once a minute, so the table holds only the addresses of the last minute or two.
    /// </summary>
    public sealed class SignInRateLimiter(IOptions<IdentityConfiguration> options, TimeProvider time)
    {
        private static readonly TimeSpan WindowLength = TimeSpan.FromMinutes(1);

        private readonly int _limit = options.Value.SignInRequestsPerMinute;
        private readonly Dictionary<string, Window> _windows = new(StringComparer.Ordinal);
        private readonly Lock _gate = new();
        private DateTimeOffset _nextSweep = DateTimeOffset.MinValue;

        /// <summary>
        /// Counts a request from <paramref name="clientAddress"/> and returns true, or, when its window is full, returns
        /// false with the time until that window ends. A refused request is not counted.
        /// </summary>
        public bool TryAcquire(string clientAddress, out TimeSpan retryAfter)
        {
            var now = time.GetUtcNow();
            lock (_gate)
            {
                Sweep(now);

                if (!_windows.TryGetValue(clientAddress, out var window) || now >= window.Ends)
                {
                    window = new Window(now + WindowLength, 0);
                }

                if (window.Count >= _limit)
                {
                    retryAfter = window.Ends - now;
                    return false;
                }

                _windows[clientAddress] = window with { Count = window.Count + 1 };
                retryAfter = TimeSpan.Zero;
                return true;
            }
        }

        private void Sweep(DateTimeOffset now)
        {
            if (now < _nextSweep)
            {
                return;
            }

            foreach (var ended in _windows.Where(entry => now >= entry.Value.Ends).Select(entry => entry.Key).ToList())
            {
                _windows.Remove(ended);
            }

            _nextSweep = now + WindowLength;
        }

        private readonly record struct Window(DateTimeOffset Ends, int Count);
    }
}
