using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace SamplePlugin
{
    /// <summary>One of a type that no host here has, and that the framework reads as a list once health checks are added.</summary>
    public sealed class PluginHealthCheckPublisher : IHealthCheckPublisher
    {
        public Task PublishAsync(HealthReport report, CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }
    }
}
