using Microsoft.Extensions.Hosting;

namespace SamplePlugin
{
    /// <summary>A background service that has a test do its work, as a step called <c>ExecuteAsync</c>.</summary>
    public sealed class PluginBackgroundService(Func<string, CancellationToken, Task> on) : BackgroundService
    {
        protected override Task ExecuteAsync(CancellationToken stoppingToken)
        {
            return on(nameof(ExecuteAsync), stoppingToken);
        }
    }
}
