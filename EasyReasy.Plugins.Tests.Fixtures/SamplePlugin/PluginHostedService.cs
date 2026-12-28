using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace SamplePlugin
{
    /// <summary>A hosted service that has a test do each step, given its name; the constructor and Dispose are steps too.</summary>
    public sealed class PluginHostedService : IHostedLifecycleService, IDisposable
    {
        private readonly Func<string, CancellationToken, Task> _on;

        public PluginHostedService(Func<string, CancellationToken, Task> on)
        {
            _on = on;
            _on("constructor", CancellationToken.None).GetAwaiter().GetResult();
        }

        /// <summary>As a plugin that uses the service itself too does.</summary>
        public static void AddAsASingletonToo(IServiceCollection services)
        {
            services.AddSingleton<PluginHostedService>().AddHostedService(provider => provider.GetRequiredService<PluginHostedService>());
        }

        /// <summary>Nothing but the method that makes it tells that it is of the plugin.</summary>
        public static void AddUndeclared(IServiceCollection services)
        {
            services.AddSingleton<IHostedService>(provider => ActivatorUtilities.CreateInstance<PluginHostedService>(provider));
        }

        public static void AddTheSameTwice(IServiceCollection services)
        {
            ServiceDescriptor service = ServiceDescriptor.Singleton<IHostedService, PluginHostedService>();
            services.Add(service);
            services.Add(service);
        }

        public Task StartingAsync(CancellationToken cancellationToken)
        {
            return _on(nameof(StartingAsync), cancellationToken);
        }

        public Task StartAsync(CancellationToken cancellationToken)
        {
            return _on(nameof(StartAsync), cancellationToken);
        }

        public Task StartedAsync(CancellationToken cancellationToken)
        {
            return _on(nameof(StartedAsync), cancellationToken);
        }

        public Task StoppingAsync(CancellationToken cancellationToken)
        {
            return _on(nameof(StoppingAsync), cancellationToken);
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            return _on(nameof(StopAsync), cancellationToken);
        }

        public Task StoppedAsync(CancellationToken cancellationToken)
        {
            return _on(nameof(StoppedAsync), cancellationToken);
        }

        public void Dispose()
        {
            _on(nameof(Dispose), CancellationToken.None).GetAwaiter().GetResult();
        }
    }
}
