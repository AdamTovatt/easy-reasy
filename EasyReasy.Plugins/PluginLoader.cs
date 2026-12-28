using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EasyReasy.Plugins
{
    /// <summary>
    /// Loads a host's plugins. Loading one runs its code with the host's own trust; what goes wrong in loading it, in
    /// registering what it adds, in its services or controllers as the host would build them or in preparing it is the plugin's
    /// failure alone. So is what a hosted service of its own throws afterwards, or how long that takes to start. Anything else a
    /// loaded plugin does is the host's.
    /// </summary>
    /// <typeparam name="TPlugin">The entry interface of the host's contract.</typeparam>
    /// <typeparam name="TSection">The host's own part of <c>plugin.json</c>.</typeparam>
    /// <typeparam name="TRegistrations">What a plugin registered beyond its services.</typeparam>
    public sealed class PluginLoader<TPlugin, TSection, TRegistrations>
        where TPlugin : class
        where TSection : notnull
        where TRegistrations : class
    {
        /// <summary>A task cannot be waited for with a limit of 50 days or more.</summary>
        private static readonly TimeSpan LongestLimit = TimeSpan.FromDays(49);

        private readonly PluginHost<TPlugin, TSection, TRegistrations> _host;
        private readonly PluginManifestReader<TSection> _manifests;
        private readonly SharedAssemblyNames _shared;
        private readonly IReadOnlySet<Type> _extensibleServices;
        private readonly IReadOnlySet<Assembly> _hostsOwn;
        private readonly TimeSpan _hostedServiceStartLimit;

        /// <summary>Makes the loader of the plugins of <paramref name="host"/>.</summary>
        public PluginLoader(PluginHost<TPlugin, TSection, TRegistrations> host)
        {
            _host = host;
            _manifests = new PluginManifestReader<TSection>(host.Api, host.ReadSection);
            _shared = new SharedAssemblyNames([.. FrameworkAssemblies.OfTheProjectOf(host.GetType()), .. host.SharedAssemblies, typeof(TPlugin).Assembly.GetName().Name!]);
            _extensibleServices = host.ExtensibleServices.ToHashSet();
            if (_extensibleServices.FirstOrDefault(ListServices.IsList) is { } list)
            {
                throw new InvalidOperationException($"{host.GetType().Name}.{nameof(host.ExtensibleServices)} has {list}. It must name the type of a single service, not of all there are.");
            }

            _hostsOwn = new HashSet<Assembly> { host.GetType().Assembly, typeof(TPlugin).Assembly };
            _hostedServiceStartLimit = host.HostedServiceStartLimit;
            if (_hostedServiceStartLimit != Timeout.InfiniteTimeSpan && (_hostedServiceStartLimit <= TimeSpan.Zero || _hostedServiceStartLimit > LongestLimit))
            {
                throw new InvalidOperationException($"{host.GetType().Name}.{nameof(host.HostedServiceStartLimit)} is {_hostedServiceStartLimit}. It must be more than zero and at most {LongestLimit}, or Timeout.InfiniteTimeSpan for no limit.");
            }
        }

        /// <summary>How long a hosted service still starting has to end that when the server stops. A test may want less.</summary>
        internal TimeSpan HostedServiceStartGrace { get; init; } = TimeSpan.FromSeconds(5);

        /// <summary>
        /// Loads the plugins in <paramref name="pluginsFolder"/> as the host starts, in order of id, adding what each registers
        /// to the host's own registrations, which must all be there. One that cannot be loaded is logged and skipped, leaving
        /// both the services and the controllers as they were, as are those that share an id. (Not undone is what a
        /// registration did to an object registered before it, such as the names <c>AddHttpClient&lt;T&gt;</c> keeps.) The
        /// catalog it answers is registered too, before any plugin is loaded, so that services made from it can be checked.
        /// </summary>
        /// <param name="pluginsFolder">The folder whose folders are the plugins; none are loaded when it is null or blank, or cannot be read, which is logged.</param>
        /// <param name="mvc">The host's services and controllers.</param>
        /// <param name="logger">Told of each plugin loaded or skipped.</param>
        public PluginCatalog<TSection, TRegistrations> LoadAll(string? pluginsFolder, IMvcBuilder mvc, ILogger logger)
        {
            List<LoadedPlugin<TSection, TRegistrations>> loaded = new List<LoadedPlugin<TSection, TRegistrations>>();
            List<SkippedPlugin> skipped = new List<SkippedPlugin>();
            List<HostedServiceStatus> hostedServices = new List<HostedServiceStatus>();
            PluginCatalog<TSection, TRegistrations>? catalog = null;
            AddCatalog(mvc.Services, () => catalog);
            ListServices lists = ListsAmong(mvc.Services);
            IReadOnlyList<PluginCandidate<TSection>> candidates = FindOrLog(pluginsFolder, logger);
            ILookup<string?, PluginCandidate<TSection>> byId = candidates.ToLookup(candidate => candidate.Id);

            foreach (PluginCandidate<TSection> candidate in candidates.OrderBy(candidate => candidate.Id, StringComparer.Ordinal))
            {
                try
                {
                    PluginCandidate<TSection>? other = candidate.Id == null ? null : byId[candidate.Id].FirstOrDefault(each => each.Folder != candidate.Folder);
                    if (other != null)
                    {
                        throw new PluginRefusedException($"The plugin in {other.Folder} has the id {candidate.Id} too.");
                    }

                    LoadedPlugin<TSection, TRegistrations> plugin = LoadAtStartup(candidate, mvc, lists, hostedServices);
                    loaded.Add(plugin);
                    logger.LogInformation("Loaded the plugin {Id} {Version} from {Folder}.", plugin.Manifest.Id, plugin.Manifest.Version, candidate.Folder);
                }
                catch (PluginRefusedException refusal)
                {
                    logger.LogError(refusal.InnerException, "Skipped the plugin in {Folder}: {Reason}", candidate.Folder, refusal.Message);
                    skipped.Add(candidate.SkippedFor(refusal.Message));
                }
            }

            catalog = new PluginCatalog<TSection, TRegistrations>(loaded, skipped.OrderBy(plugin => plugin.Folder, StringComparer.Ordinal).ToList(), hostedServices);
            return catalog;
        }

        /// <summary>
        /// Loads the plugin in <paramref name="folder"/> as <see cref="LoadAll"/> does, but for
        /// <see cref="PluginHost{TPlugin, TSection, TRegistrations}.Prepare"/>, to tell whether the host would load it. What it
        /// registers is thrown away.
        /// </summary>
        /// <exception cref="PluginRefusedException">It cannot be loaded.</exception>
        public LoadedPlugin<TSection, TRegistrations> Check(string folder, IMvcBuilder mvc)
        {
            using TrialParts parts = new TrialParts(mvc.PartManager);
            ServiceCollection services = CopyOf(mvc.Services);
            AddCatalog(services, () => null);
            return Load(Read(folder), services, ListsAmong(services), parts).Plugin;
        }

        /// <summary>
        /// Has the plugin in <paramref name="folder"/> register what it adds, and no more, for a child process to do its work
        /// in: its controllers and web UI are not looked at, it is not prepared, and <paramref name="services"/>, the host's
        /// own, get none of its services.
        /// </summary>
        /// <exception cref="PluginRefusedException">It cannot be loaded, or has no server assembly.</exception>
        public RegisteredPlugin<TSection, TRegistrations> RegisterOnly(string folder, IServiceCollection services)
        {
            PluginManifest<TSection> manifest = Read(folder).RequireManifest();
            return manifest.ServerAssemblyPath == null
                ? throw new PluginRefusedException($"The plugin in {manifest.Folder} has no server assembly.")
                : Register(manifest, manifest.ServerAssemblyPath, services, ListsAmong(services)).Plugin;
        }

        /// <summary>
        /// The plugins in <paramref name="pluginsFolder"/> as they are now, loading none: every folder directly under it, and
        /// every link, so that one that leads to no folder is told of rather than left out. A folder that several lead to is found once.
        /// </summary>
        /// <exception cref="PluginsFolderException">The folder cannot be read, which says nothing of what plugins there are.</exception>
        public IReadOnlyList<PluginCandidate<TSection>> Find(string pluginsFolder)
        {
            try
            {
                return Directory.GetFileSystemEntries(pluginsFolder)
                    .Where(entry => Directory.Exists(entry) || new FileInfo(entry).LinkTarget != null)
                    .Select(Read)
                    .DistinctBy(candidate => candidate.Folder)
                    .ToList();
            }
            catch (Exception exception)
            {
                throw new PluginsFolderException($"{_host.FolderSetting}, {pluginsFolder}, could not be read: {exception.Message}", exception);
            }
        }

        /// <summary>What the <c>plugin.json</c> in <paramref name="folder"/>, which need not exist, says, loading nothing.</summary>
        public PluginCandidate<TSection> Read(string folder)
        {
            return _manifests.Read(folder);
        }

        private IReadOnlyList<PluginCandidate<TSection>> FindOrLog(string? pluginsFolder, ILogger logger)
        {
            if (string.IsNullOrWhiteSpace(pluginsFolder))
            {
                return [];
            }

            try
            {
                return Find(pluginsFolder);
            }
            catch (PluginsFolderException exception)
            {
                logger.LogError("No plugins are loaded: {Problem}", exception.Message);
                return [];
            }
        }

        private ListServices ListsAmong(IServiceCollection hostServices)
        {
            return new ListServices(hostServices, _extensibleServices, _hostsOwn);
        }

        private LoadedPlugin<TSection, TRegistrations> LoadAtStartup(PluginCandidate<TSection> candidate, IMvcBuilder mvc, ListServices lists, List<HostedServiceStatus> hostedServices)
        {
            using TrialParts parts = new TrialParts(mvc.PartManager);
            Trial trial = Load(candidate, mvc.Services, lists, parts);
            Attempt("It could not be prepared", () => _host.Prepare(trial.Plugin));

            if (trial.Context != null)
            {
                hostedServices.AddRange(HostedServiceGuarding.PutIn(trial.Services, trial.Context, trial.Plugin.Manifest.Id, _hostedServiceStartLimit, HostedServiceStartGrace));
            }

            parts.Keep();
            Replace(mvc.Services, trial.Services);
            return trial.Plugin;
        }

        /// <summary>Loads a plugin, its controllers added to <paramref name="parts"/>, for the caller to keep.</summary>
        private Trial Load(PluginCandidate<TSection> candidate, IServiceCollection hostServices, ListServices lists, TrialParts parts)
        {
            PluginManifest<TSection> manifest = candidate.RequireManifest();
            PluginUi? ui = Attempt("Its ui folder could not be read", () => PluginUiReader.Read(manifest.Id, manifest.Folder));
            if (manifest.ServerAssemblyPath == null)
            {
                return new Trial(new LoadedPlugin<TSection, TRegistrations>(manifest, ui, null), null, CopyOf(hostServices));
            }

            (RegisteredPlugin<TSection, TRegistrations> registered, PluginAssembly loaded, IServiceCollection services) = Register(manifest, manifest.ServerAssemblyPath, hostServices, lists);

            // Here rather than the host's to add, so that no host lets a plugin's controllers take its own addresses.
            PluginActionProvider actions = new PluginActionProvider(loaded.Context, _host.AccessTo);
            services.AddSingleton<IActionDescriptorProvider>(actions);
            services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<MvcOptions>>(new EndpointRoutingRequired()));
            parts.Add(loaded.Assembly);
            Attempt("Its controllers could not be built", () => ControllerEndpoints.AddAsServices(loaded.Context, services, parts.Manager));

            Attempt("Its services could not be made", () => ServiceValidation.RequireMakeable(hostServices, services));
            Attempt("Its controllers could not be built", () => ControllerEndpoints.RequireRoutable(loaded.Context, services, actions, parts.Manager));

            return new Trial(new LoadedPlugin<TSection, TRegistrations>(manifest, ui, registered.Registrations), loaded.Context, services);
        }

        private (RegisteredPlugin<TSection, TRegistrations> Plugin, PluginAssembly Assembly, IServiceCollection Services) Register(PluginManifest<TSection> manifest, string assemblyPath, IServiceCollection hostServices, ListServices lists)
        {
            PluginAssembly loaded = Attempt("Its server assembly could not be loaded", () => PluginAssembly.Load(manifest.Id, assemblyPath, _shared, typeof(TPlugin)));
            IServiceCollection services = CopyOf(hostServices);
            TRegistrations registrations = Attempt("Registering its services failed", () => _host.Register((TPlugin)Activator.CreateInstance(loaded.Entry)!, manifest, services));
            Attempt("Its services could not be read", () => new HostServices(hostServices, lists).RequireKept(services, loaded.Context));
            return (new RegisteredPlugin<TSection, TRegistrations>(manifest, registrations), loaded, services);
        }

        /// <summary>Registers the catalog, which <paramref name="catalog"/> answers once the plugins are loaded.</summary>
        private static void AddCatalog(IServiceCollection services, Func<PluginCatalog<TSection, TRegistrations>?> catalog)
        {
            services.AddSingleton(provider => catalog() ?? throw new InvalidOperationException("The catalog of plugins is made once they are loaded."));
        }

        private static ServiceCollection CopyOf(IServiceCollection services)
        {
            ServiceCollection copy = new ServiceCollection();
            Replace(copy, services);
            return copy;
        }

        private static void Replace<T>(ICollection<T> items, IEnumerable<T> replacement)
        {
            items.Clear();
            foreach (T item in replacement)
            {
                items.Add(item);
            }
        }

        private static void Attempt(string failure, Action step)
        {
            Attempt<object?>(failure, () =>
            {
                step();
                return null;
            });
        }

        /// <summary>Runs <paramref name="step"/>, whose failure, whatever it is, is the plugin's.</summary>
        private static T Attempt<T>(string failure, Func<T> step)
        {
            try
            {
                return step();
            }
            catch (PluginRefusedException)
            {
                throw;
            }
            catch (Exception exception)
            {
                Exception cause = PluginFailure.CauseOf(exception);
                throw new PluginRefusedException($"{failure}: {cause.Message}", cause);
            }
        }

        /// <summary>A plugin as it is loaded, before the host has any of it.</summary>
        /// <param name="Plugin">The plugin.</param>
        /// <param name="Context">Its assemblies; null when it has no server assembly.</param>
        /// <param name="Services">The host's services with the plugin's among them, as a collection of their own.</param>
        private sealed record Trial(LoadedPlugin<TSection, TRegistrations> Plugin, PluginLoadContext? Context, IServiceCollection Services);
    }
}
