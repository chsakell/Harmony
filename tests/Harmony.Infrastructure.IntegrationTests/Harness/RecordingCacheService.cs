using Harmony.Application.Contracts.Services;
using Harmony.Domain.Contracts;

// ICacheService is declared without nullable annotations (see PassThroughCacheService).
#nullable disable

namespace Harmony.Infrastructure.IntegrationTests.Harness
{
    /// <summary>
    /// A <see cref="PassThroughCacheService"/> that records every evicted key and whether the request's database
    /// transaction was still open at the eviction (spec #35, NFR-504). An eviction with a cancelled token throws, as
    /// <see cref="ICacheService"/> allows, and is not recorded.
    /// </summary>
    public sealed class RecordingCacheService(Func<bool> inTransaction) : ICacheService
    {
        private readonly PassThroughCacheService inner = new();
        private readonly List<Evicted> evicted = [];

        public IReadOnlyList<Evicted> Evicted => evicted;

        public Task RemoveAsync(string cacheKey, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            evicted.Add(new Evicted(cacheKey, inTransaction()));
            return inner.RemoveAsync(cacheKey, cancellationToken);
        }

        public Task<TItem> GetAsync<TItem>(string cacheKey, CancellationToken cancellationToken = default) =>
            inner.GetAsync<TItem>(cacheKey, cancellationToken);

        public Task<TItem> GetOrCreateAsync<TItem>(string cacheKey, Func<Task<TItem>> dataRetriever, TimeSpan expiration,
            CancellationToken cancellationToken = default) => inner.GetOrCreateAsync(cacheKey, dataRetriever, expiration, cancellationToken);

        public Task<Dictionary<string, string>> HashGetAllAsync(string cacheKey) => inner.HashGetAllAsync(cacheKey);

        public Task<Dictionary<I, T>> HashGetAllAsync<I, T>(string cacheKey) => inner.HashGetAllAsync<I, T>(cacheKey);

        public Task<Dictionary<I, T>> HashMGetFields<I, T>(string cacheKey, List<string> fields) => inner.HashMGetFields<I, T>(cacheKey, fields);

        public Task<T> HashGetAllAsync<T>(string cacheKey, Func<Dictionary<string, string>, T> converter) =>
            inner.HashGetAllAsync(cacheKey, converter);

        public Task<T> HashGetAllOrCreateAsync<T>(string cacheKey, Func<Dictionary<string, string>, T> converter,
            Func<Task<T>> dataRetriever, TimeSpan? expiration = null)
            where T : IHashable => inner.HashGetAllOrCreateAsync(cacheKey, converter, dataRetriever, expiration);

        public Task<T> HashGetAsync<T>(string cacheKey, string field) => inner.HashGetAsync<T>(cacheKey, field);

        public Task<bool> HashMSetAsync<I, T>(string cacheKey, Dictionary<I, T> vals, TimeSpan? expiration = null) =>
            inner.HashMSetAsync(cacheKey, vals, expiration);

        public Task<bool> HashMSetAsync(string cacheKey, Dictionary<string, string> vals, TimeSpan? expiration = null) =>
            inner.HashMSetAsync(cacheKey, vals, expiration);

        public Task<bool> HashHSetAsync(string cacheKey, string field, string value) => inner.HashHSetAsync(cacheKey, field, value);

        public Task<long> HashDeleleFields(string cacheKey, IList<string> fields = null) => inner.HashDeleleFields(cacheKey, fields);

        public Task<long> HashDeleleField(string cacheKey, string field) => inner.HashDeleleField(cacheKey, field);
    }

    public sealed record Evicted(string Key, bool InTransaction);
}
