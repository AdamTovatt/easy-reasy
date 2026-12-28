using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace EasyReasy.Plugins.Tests.TestUtilities
{
    /// <summary>Has a server's log keep what the library itself logs in <paramref name="logger"/>, and nothing of the framework's.</summary>
    public sealed class RecordingLoggerProvider(RecordingLogger logger) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName)
        {
            return categoryName.StartsWith("EasyReasy.Plugins", StringComparison.Ordinal) ? logger : NullLogger.Instance;
        }

        public void Dispose()
        {
        }
    }
}
