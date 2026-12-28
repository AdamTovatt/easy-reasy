using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace EasyReasy.Plugins
{
    /// <summary>
    /// What one host's plugins are, and what it does with them. A <see cref="PluginLoader{TPlugin, TSection, TRegistrations}"/>
    /// loads plugins by it. Whatever <see cref="ReadSection"/>, <see cref="Register"/>, <see cref="AccessTo"/> or
    /// <see cref="Prepare"/> throws as a plugin is loaded skips the plugin it was called for, with the message as part of the
    /// reason, and leaves nothing of it behind.
    /// </summary>
    /// <typeparam name="TPlugin">The entry interface of the host's contract, which a plugin's server assembly has one public class implementing.</typeparam>
    /// <typeparam name="TSection">The host's own part of <c>plugin.json</c>.</typeparam>
    /// <typeparam name="TRegistrations">What a plugin registered beyond its services.</typeparam>
    public abstract class PluginHost<TPlugin, TSection, TRegistrations>
        where TPlugin : class
        where TSection : notnull
        where TRegistrations : class
    {
        /// <summary>The <c>api</c> a <c>plugin.json</c> must name to be loaded.</summary>
        public abstract int Api { get; }

        /// <summary>
        /// The name of the setting the host reads the plugins folder from, for the message that the folder cannot be read. Only the
        /// name is used: the folder itself is given to <see cref="PluginLoader{TPlugin, TSection, TRegistrations}.LoadAll"/>.
        /// </summary>
        public abstract string FolderSetting { get; }

        /// <summary>
        /// The simple names of the assemblies that every plugin gets from the host beside the framework's and that of
        /// <typeparamref name="TPlugin"/>: any other whose types the contract exposes. A plugin built against a later version
        /// of a shared assembly than the host has is refused.
        /// </summary>
        public virtual IEnumerable<string> SharedAssemblies => [];

        /// <summary>
        /// The host's service types that plugins may add to: those of which it reads every service there is, as an
        /// <see cref="IEnumerable{T}"/>. An open generic stands for each type it can be. A plugin that adds one more of any other
        /// type from the assemblies of this class or of <typeparamref name="TPlugin"/> is skipped. For types of any other assembly,
        /// the framework's, packages' and those of the host's other projects, the loader looks at what constructors take; one it does
        /// not find that way can be named here too. Where the host also takes a single service of a type it names, it gets the last
        /// one added, which may be a plugin's. A key the host has a type under stays closed, named or not.
        /// </summary>
        public virtual IEnumerable<Type> ExtensibleServices => [];

        /// <summary>
        /// How long the server waits, as it starts, for each hosted service of a plugin's to start: 30 seconds unless overridden.
        /// It then goes on without it, and the service may still start. <see cref="Timeout.InfiniteTimeSpan"/> waits for as long
        /// as it takes; zero, less, or more than 49 days is refused as the loader is made.
        /// </summary>
        public virtual TimeSpan HostedServiceStartLimit => TimeSpan.FromSeconds(30);

        /// <summary>
        /// Who may call an action of a plugin's controllers. A policy guards it whatever it declares, <c>[AllowAnonymous]</c>
        /// included; roles, schemes and named policies of an <c>[Authorize]</c> of its own hold too, but a plain one asks for
        /// this policy rather than the host's default. Endpoint routing, ASP.NET Core's default, is required: with
        /// <c>EnableEndpointRouting</c> off, plugins with a server assembly are skipped or the server does not start.
        /// Null leaves the action as it is written: open to anyone, unless it or the host's fallback policy says otherwise.
        /// <para>
        /// It is asked once about each action, as the plugin is loaded, and the answer holds while the server runs. An action
        /// that only a later change to the host's MVC brings is asked about when it appears, and what this throws then fails
        /// the server, not the plugin.
        /// </para>
        /// <para>It is not asked about the plugin's web UI files, which anyone may read.</para>
        /// </summary>
        /// <param name="attributes">
        /// The attributes on the action's controller and on the action, in that order. The contract may have one of its own, such
        /// as one that opens an action to anyone.
        /// </param>
        public abstract AuthorizationPolicy? AccessTo(IReadOnlyList<Attribute> attributes);

        /// <summary>
        /// Reads the host's own part of <c>plugin.json</c>. A <see cref="PluginRefusedException"/> refuses the plugin with
        /// its message alone as the reason.
        /// </summary>
        /// <param name="manifest">The whole file, valid only during the call: what is kept of it is cloned.</param>
        /// <param name="identity">Which plugin it is of.</param>
        public abstract TSection ReadSection(JsonElement manifest, PluginIdentity identity);

        /// <summary>
        /// Calls the plugin's entry, so that it registers its services in <paramref name="services"/>, and returns whatever else
        /// the host's contract lets it register. It is called at startup, by <see cref="PluginCheckCommand"/> and in child
        /// processes, so it must do nothing else, such as write a file.
        /// </summary>
        /// <param name="plugin">The plugin's entry, made anew.</param>
        /// <param name="manifest">Its <c>plugin.json</c>.</param>
        /// <param name="services">
        /// The plugin's own copy of the host's services, to add its own to: a copy rather than an empty collection, since
        /// the framework's own registrations (<c>AddHttpClient</c>, <c>AddLogging</c>) add to what is already there. When this
        /// returns, a plugin is refused that has removed or moved one of the host's, or added another of a type the host has that
        /// does not take several, which <see cref="ExtensibleServices"/> has a say in.
        /// </param>
        public abstract TRegistrations Register(TPlugin plugin, PluginManifest<TSection> manifest, IServiceCollection services);

        /// <summary>
        /// The last step of loading a plugin, taken only when the server starts, once everything else about the plugin has
        /// loaded. It may have effects, such as bringing the plugin's database up to its schema. None of the plugin's services
        /// runs yet.
        /// </summary>
        public virtual void Prepare(LoadedPlugin<TSection, TRegistrations> plugin)
        {
        }
    }
}
