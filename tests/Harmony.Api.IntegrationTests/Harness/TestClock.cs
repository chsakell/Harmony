namespace Harmony.Api.IntegrationTests.Harness
{
    /// <summary>
    /// A clock a test moves by hand, for session expiry (spec #44, FR-324, FR-325). Give it to
    /// <see cref="ApiTestHost.CreateFactory"/>; the Api's services read time from <see cref="TimeProvider"/>.
    /// </summary>
    public sealed class TestClock(DateTimeOffset start) : TimeProvider
    {
        private readonly object gate = new();
        private DateTimeOffset now = start;

        public TestClock()
            : this(DateTimeOffset.UtcNow)
        {
        }

        public override DateTimeOffset GetUtcNow()
        {
            lock (gate)
            {
                return now;
            }
        }

        public void Advance(TimeSpan by)
        {
            lock (gate)
            {
                now += by;
            }
        }
    }
}
