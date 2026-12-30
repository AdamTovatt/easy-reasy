using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace EasyReasy.Commands.Mcp.Tests
{
    /// <summary>
    /// Keeps what the tools log.
    /// </summary>
    internal sealed class RecordingLoggerProvider : ILoggerProvider
    {
        private readonly ConcurrentQueue<LoggedFailure> _entries = new ConcurrentQueue<LoggedFailure>();

        public IReadOnlyList<LoggedFailure> OfTools => _entries.Where(entry => entry.Category == ToolLog.Category).ToArray();

        public ILogger CreateLogger(string categoryName)
        {
            return new Logger(categoryName, _entries);
        }

        public void Dispose()
        {
        }

        public sealed record LoggedFailure(string Category, LogLevel Level, string Message, Exception? Exception);

        private sealed class Logger : ILogger
        {
            private readonly string _category;
            private readonly ConcurrentQueue<LoggedFailure> _entries;

            public Logger(string category, ConcurrentQueue<LoggedFailure> entries)
            {
                _category = category;
                _entries = entries;
            }

            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull
            {
                return null;
            }

            public bool IsEnabled(LogLevel logLevel)
            {
                return true;
            }

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                _entries.Enqueue(new LoggedFailure(_category, logLevel, formatter(state, exception), exception));
            }
        }
    }
}
