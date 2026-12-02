using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Harmony.Api.IntegrationTests.Harness
{
    /// <summary>One log entry the Api wrote: its category, level, rendered message and named values.</summary>
    public sealed record LogEntry(string Category, LogLevel Level, string Message, IReadOnlyDictionary<string, object?> Values);

    /// <summary>
    /// A logger provider that keeps every entry the test host writes (spec #27, NFR-206). The Api logs through
    /// Serilog with <c>writeToProviders: true</c>, so entries reach registered providers too. Entries from all tests
    /// share one list: filter by an ID that only your test uses.
    /// </summary>
    public sealed class CapturedLogs : ILoggerProvider
    {
        private readonly ConcurrentQueue<LogEntry> entries = new();

        public IReadOnlyList<LogEntry> Entries => [.. entries];

        public ILogger CreateLogger(string categoryName) => new Logger(categoryName, entries);

        public void Dispose()
        {
        }

        private sealed class Logger(string category, ConcurrentQueue<LogEntry> entries) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                var values = state is IEnumerable<KeyValuePair<string, object?>> pairs
                    ? pairs.GroupBy(pair => pair.Key).ToDictionary(group => group.Key, group => group.Last().Value)
                    : [];
                entries.Enqueue(new LogEntry(category, logLevel, formatter(state, exception), values));
            }
        }
    }
}
