using Microsoft.Extensions.Logging;

namespace EasyReasy.Plugins.Tests.TestUtilities
{
    /// <summary>Keeps what is logged, each message after its level, and the exceptions logged with them.</summary>
    public sealed class RecordingLogger : ILogger
    {
        public List<string> Messages { get; } = new List<string>();

        public List<Exception?> Exceptions { get; } = new List<Exception?>();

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
            Messages.Add($"{logLevel}: {formatter(state, exception)}");
            Exceptions.Add(exception);
        }
    }
}
