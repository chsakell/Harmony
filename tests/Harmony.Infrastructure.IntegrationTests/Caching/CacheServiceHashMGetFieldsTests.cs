using Harmony.Application.Contracts.Services;
using Harmony.Application.DTO.Summaries;
using Harmony.Caching.Extensions;
using Harmony.Infrastructure.IntegrationTests.Harness;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace Harmony.Infrastructure.IntegrationTests.Caching
{
    /// <summary>
    /// <see cref="ICacheService.HashMGetFields{I, T}"/> on both cache providers, registered as the hosts register them
    /// (<c>AddCaching</c> with <c>CacheProvider</c>). Creating or deleting a link reads both cards' summaries with it;
    /// a summary that is not cached is absent from the result, never an exception (#29 in memory, #32 on Redis).
    /// Every test uses its own key, so tests can share the run's Redis instance.
    /// </summary>
    [Trait("Bug", "29")]
    [Trait("Bug", "32")]
    public class CacheServiceHashMGetFieldsTests(DatabaseServers servers)
    {
        public static TheoryData<string> Providers => ["InMemory", "Redis"];

        [Theory]
        [MemberData(nameof(Providers))]
        public async Task HashMGetFields_KeyNotCached_ReturnsEmpty(string provider)
        {
            await using var services = await CreateServicesAsync(provider);
            var cache = services.GetRequiredService<ICacheService>();
            var key = NewKey();

            var summaries = await cache.HashMGetFields<Guid, CardSummary>(key, [Guid.NewGuid().ToString(), Guid.NewGuid().ToString()]);

            summaries.ShouldBeEmpty();
        }

        [Theory]
        [MemberData(nameof(Providers))]
        public async Task HashMGetFields_OneFieldNotCached_ReturnsCachedFieldOnly(string provider)
        {
            await using var services = await CreateServicesAsync(provider);
            var cache = services.GetRequiredService<ICacheService>();
            var key = NewKey();
            var cached = Guid.NewGuid();
            var notCached = Guid.NewGuid();
            await cache.HashMSetAsync(key, new Dictionary<Guid, CardSummary> { [cached] = new() { CardId = cached, TotalLinks = 2 } });

            var summaries = await cache.HashMGetFields<Guid, CardSummary>(key, [cached.ToString(), notCached.ToString()]);

            summaries.Keys.ShouldBe([cached]);
            summaries[cached].TotalLinks.ShouldBe(2);
        }

        [Theory]
        [MemberData(nameof(Providers))]
        public async Task HashMGetFields_AllFieldsCached_ReturnsRequestedFields(string provider)
        {
            await using var services = await CreateServicesAsync(provider);
            var cache = services.GetRequiredService<ICacheService>();
            var key = NewKey();
            var first = Guid.NewGuid();
            var second = Guid.NewGuid();
            var other = Guid.NewGuid();
            await cache.HashMSetAsync(key, new Dictionary<Guid, CardSummary>
            {
                [first] = new() { CardId = first, TotalLinks = 1 },
                [second] = new() { CardId = second, TotalLinks = 3 },
                [other] = new() { CardId = other },
            });

            var summaries = await cache.HashMGetFields<Guid, CardSummary>(key, [first.ToString(), second.ToString()]);

            summaries.Keys.OrderBy(id => id).ShouldBe(new[] { first, second }.OrderBy(id => id));
            summaries[first].TotalLinks.ShouldBe(1);
            summaries[second].TotalLinks.ShouldBe(3);
        }

        private async Task<ServiceProvider> CreateServicesAsync(string provider)
        {
            var settings = new Dictionary<string, string?> { ["CacheProvider"] = provider };
            if (provider == "Redis")
            {
                settings["RedisConnectionString"] = await servers.GetRedisConnectionStringAsync();
            }

            var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
            return new ServiceCollection().AddLogging().AddCaching(configuration).BuildServiceProvider();
        }

        private static string NewKey() => $"hash-mget-fields-test-{Guid.NewGuid()}";
    }
}
