using Microsoft.Extensions.Logging;

namespace EasyReasy.Plugins.Tests.TestUtilities
{
    /// <summary>Keeps what is logged, from any thread: each message after its level, and the exceptions logged with them.</summary>
    public sealed class RecordingLogger : ILogger
    {
        private readonly Lock _lock = new Lock();
        private readonly List<(string Message, Exception? Exception)> _logged = new List<(string Message, Exception? Exception)>();

        /// <summary>The messages so far.</summary>
        public IReadOnlyList<string> Messages => Logged(entry => entry.Message);

        /// <summary>The exception of each message so far, null where there was none.</summary>
        public IReadOnlyList<Exception?> Exceptions => Logged(entry => entry.Exception);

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
            lock (_lock)
            {
                _logged.Add(($"{logLevel}: {formatter(state, exception)}", exception));
            }
        }

        private IReadOnlyList<T> Logged<T>(Func<(string Message, Exception? Exception), T> part)
        {
            lock (_lock)
            {
                return _logged.Select(part).ToList();
            }
        }
    }
}
