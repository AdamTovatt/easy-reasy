using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace EasyReasy.Plugins
{
    /// <summary>Puts a <see cref="HostedServiceGuard"/> before each hosted service a plugin has registered.</summary>
    internal static class HostedServiceGuarding
    {
        /// <summary>
        /// Guards the hosted services in <paramref name="withPlugin"/> that are of a class of the plugin's, or of a package it brings,
        /// or that a method of theirs makes, each in its place, and answers how each fares. Any other of a class the plugin shares with
        /// the host, such as <c>AddHealthChecks</c> adds, stays as it is: hidden, the next plugin that adds it would add it once more.
        /// </summary>
        /// <param name="withPlugin">The host's services with the plugin's among them.</param>
        /// <param name="plugin">The plugin's assemblies.</param>
        /// <param name="pluginId">Its id.</param>
        /// <param name="startLimit">How long the host waits for one to start.</param>
        /// <param name="startGrace">How long one still starting has to end that when the server stops.</param>
        public static IReadOnlyList<HostedServiceStatus> PutIn(IServiceCollection withPlugin, PluginLoadContext plugin, string pluginId, TimeSpan startLimit, TimeSpan startGrace)
        {
            List<HostedServiceStatus> statuses = new List<HostedServiceStatus>();
            int registered = withPlugin.Count;
            for (int index = 0; index < registered; index++)
            {
                ServiceDescriptor service = withPlugin[index];
                if (!IsOwnHostedService(service, plugin))
                {
                    continue;
                }

                HostedServiceStatus status = new HostedServiceStatus(pluginId);
                Type declared = DeclaredBy(service);
                withPlugin[index] = ServiceDescriptor.Singleton<IHostedService>(provider => new HostedServiceGuard(provider, status, declared, startLimit, startGrace));

                // The container's still, to make once and to dispose of, under a key that nobody else has.
                withPlugin.Add(UnderKey(service, status));
                statuses.Add(status);
            }

            return statuses;
        }

        private static bool IsOwnHostedService(ServiceDescriptor service, PluginLoadContext plugin)
        {
            return service.ServiceType == typeof(IHostedService)
                && !service.IsKeyedService
                && (plugin.IsOver(DeclaredBy(service)) || (service.ImplementationFactory != null && plugin.Owns(service.ImplementationFactory.Method.Module.Assembly)));
        }

        /// <summary>The class it is registered as: for a factory what that is declared to answer, which may be no more than the interface.</summary>
        private static Type DeclaredBy(ServiceDescriptor service)
        {
            return service.ImplementationType ?? service.ImplementationInstance?.GetType() ?? service.ImplementationFactory!.GetType().GenericTypeArguments[1];
        }

        private static ServiceDescriptor UnderKey(ServiceDescriptor service, object key)
        {
            if (service.ImplementationInstance != null)
            {
                return new ServiceDescriptor(service.ServiceType, key, service.ImplementationInstance);
            }

            return service.ImplementationFactory is { } make
                ? new ServiceDescriptor(service.ServiceType, key, (provider, _) => make(provider), service.Lifetime)
                : new ServiceDescriptor(service.ServiceType, key, service.ImplementationType!, service.Lifetime);
        }
    }
}
