namespace Harmony.Infrastructure.IntegrationTests.Harness
{
    /// <summary>A clock that always answers the time it was given, so a stored timestamp can be asserted exactly.</summary>
    public sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
