using Microsoft.Extensions.DependencyInjection;

namespace EasyReasy.Plugins
{
    /// <summary>
    /// The services a host has before a plugin registers its own, those of the plugins loaded before it among them. The collection
    /// the plugin gets is a list it can do anything to, and becomes the host's own.
    /// </summary>
    internal sealed class HostServices
    {
        private readonly IServiceCollection _services;
        private readonly ListServices _lists;

        public HostServices(IServiceCollection services, ListServices lists)
        {
            _services = services;
            _lists = lists;
        }

        /// <summary>
        /// Refuses a plugin unless <paramref name="withPlugin"/> has all of the host's as they were and in their order, since the
        /// last of a type is the one that is used, and beside them none that the host would get in place of its own.
        /// </summary>
        /// <param name="withPlugin">The host's services after the plugin has registered its own among them.</param>
        /// <param name="plugin">The plugin's assemblies.</param>
        /// <exception cref="PluginRefusedException">The plugin has changed what the host gets.</exception>
        public void RequireKept(IServiceCollection withPlugin, PluginLoadContext plugin)
        {
            ILookup<bool, ServiceDescriptor> byHost = withPlugin.ToLookup(_services.ToHashSet().Contains);
            RequireAsTheyWere(byHost[true].ToList());

            // The container takes such a service for the list itself, over all there are of the type.
            ServiceDescriptor? all = byHost[false].FirstOrDefault(added => ListServices.IsList(added.ServiceType) && !plugin.IsOver(added.ServiceType));
            if (all != null)
            {
                throw new PluginRefusedException($"It registers {NameOf(all)}, which would be used in place of every {all.ServiceType.GetGenericArguments()[0]} there is.");
            }

            ServiceDescriptor? instead = byHost[false].FirstOrDefault(added => IsInsteadOfTheHosts(added, plugin));
            if (instead != null)
            {
                string hint = instead.IsKeyedService ? string.Empty : $" A server that reads all there are of a type can say so in its PluginHost.{nameof(PluginHost<,,>.ExtensibleServices)}.";
                throw new PluginRefusedException($"It registers {NameOf(instead)}, which the server or a plugin loaded before it has already.{hint}");
            }
        }

        private void RequireAsTheyWere(IReadOnlyList<ServiceDescriptor> now)
        {
            if (now.SequenceEqual(_services))
            {
                return;
            }

            int same = now.Zip(_services).TakeWhile(pair => pair.First == pair.Second).Count();
            throw new PluginRefusedException(now.Count.CompareTo(_services.Count) switch
            {
                < 0 => $"It removes the server's service {NameOf(_services[same])}.",
                0 => $"It moves the server's service {NameOf(_services[same])}.",
                > 0 => $"It repeats the server's service {NameOf(now[same])}.",
            });
        }

        private bool IsInsteadOfTheHosts(ServiceDescriptor added, PluginLoadContext plugin)
        {
            ServiceDescriptor? used = UsedWithout(added, plugin);
            if (used == null || MakeTheSame(used, added))
            {
                return false;
            }

            return added.IsKeyedService || !_lists.Include(added.ServiceType, _services.ToList());
        }

        /// <summary>
        /// The service the host gets, without <paramref name="added"/>, when it asks for what that is of. The container looks for one
        /// of the very type before an open generic, and of the very key before one for any, and takes the last.
        /// </summary>
        private ServiceDescriptor? UsedWithout(ServiceDescriptor added, PluginLoadContext plugin)
        {
            // The host asks for no open generic of its own over a type of the plugin's.
            Type[] types = plugin.IsOver(added.ServiceType) ? [added.ServiceType] : [added.ServiceType, ListServices.Definition(added.ServiceType)];
            object?[] keys = added.IsKeyedService ? [added.ServiceKey, KeyedService.AnyKey] : [null];

            return types
                .SelectMany(type => keys.Select(key => _services.LastOrDefault(service => service.ServiceType == type && Equals(service.ServiceKey, key))))
                .FirstOrDefault(service => service != null);
        }

        /// <summary>Whether both have one class made, as when each of two adds an authentication scheme of the same handler.</summary>
        private static bool MakeTheSame(ServiceDescriptor one, ServiceDescriptor other)
        {
            Type? implementation = ListServices.ImplementationOf(one);
            return implementation != null && implementation == ListServices.ImplementationOf(other) && one.Lifetime == other.Lifetime;
        }

        private static string NameOf(ServiceDescriptor service)
        {
            return service.IsKeyedService ? $"{service.ServiceType} (key {service.ServiceKey})" : service.ServiceType.ToString();
        }
    }
}
