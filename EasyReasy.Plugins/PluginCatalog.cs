namespace EasyReasy.Plugins
{
    /// <summary>The plugins found when the host started, which do not change while it runs, and what is wrong with their hosted services.</summary>
    /// <typeparam name="TSection">The host's own part of <c>plugin.json</c>.</typeparam>
    /// <typeparam name="TRegistrations">What a plugin registered beyond its services.</typeparam>
    public sealed class PluginCatalog<TSection, TRegistrations>
        where TSection : notnull
        where TRegistrations : class
    {
        /// <summary>A host without plugins.</summary>
        public static readonly PluginCatalog<TSection, TRegistrations> Empty = new PluginCatalog<TSection, TRegistrations>([], []);

        private readonly ILookup<string, HostedServiceStatus> _hostedServices;

        /// <summary>Makes a catalog of the plugins given.</summary>
        public PluginCatalog(IReadOnlyList<LoadedPlugin<TSection, TRegistrations>> loaded, IReadOnlyList<SkippedPlugin> skipped)
            : this(loaded, skipped, [])
        {
        }

        internal PluginCatalog(IReadOnlyList<LoadedPlugin<TSection, TRegistrations>> loaded, IReadOnlyList<SkippedPlugin> skipped, IEnumerable<HostedServiceStatus> hostedServices)
        {
            _hostedServices = hostedServices.ToLookup(service => service.PluginId, StringComparer.Ordinal);
            Loaded = loaded;
            Skipped = skipped;
        }

        /// <summary>The plugins loaded, by id.</summary>
        public IReadOnlyList<LoadedPlugin<TSection, TRegistrations>> Loaded { get; }

        /// <summary>The folders whose plugin was not loaded, by folder.</summary>
        public IReadOnlyList<SkippedPlugin> Skipped { get; }

        /// <summary>The parts in the web UI of the plugins loaded that have one, by the plugin's id.</summary>
        public IEnumerable<PluginUi> Uis => Loaded.Select(plugin => plugin.Ui).OfType<PluginUi>();

        /// <summary>
        /// Why hosted services of the loaded plugin <paramref name="pluginId"/> do not run, as it is now: one problem for each guarded
        /// one that has failed, or that has not started within <see cref="PluginHost{TPlugin, TSection, TRegistrations}.HostedServiceStartLimit"/>
        /// and still has not. Empty when nothing is wrong, and for an id that no loaded plugin has.
        /// </summary>
        public IReadOnlyList<HostedServiceProblem> ProblemsOf(string pluginId)
        {
            return _hostedServices[pluginId].Select(service => service.Problem).OfType<HostedServiceProblem>().ToList();
        }
    }
}
