using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using SampleContract;

namespace EasyReasy.Plugins.Tests.TestUtilities
{
    /// <summary>A host whose section of <c>plugin.json</c> is a color and whose plugins register notes. The actions are given what each step is.</summary>
    public sealed class SampleHost : PluginHost<ISamplePlugin, string, IReadOnlyList<string>>
    {
        public override int Api => 2;

        public override string FolderSetting => "SAMPLE_PLUGINS";

        public override IEnumerable<string> SharedAssemblies => Shared;

        public IReadOnlyList<string> Shared { get; init; } = [];

        public override IEnumerable<Type> ExtensibleServices => Extensible;

        public IReadOnlyList<Type> Extensible { get; set; } = [];

        public override TimeSpan HostedServiceStartLimit => StartLimit ?? base.HostedServiceStartLimit;

        public TimeSpan? StartLimit { get; set; }

        /// <summary>What its loader gives a hosted service that is still starting as the server stops; the loader's own when null.</summary>
        public TimeSpan? StartGrace { get; set; }

        public Action<PluginIdentity> OnReadSection { get; set; } = identity => { };

        public Action<PluginManifest<string>> OnRegister { get; set; } = manifest => { };

        public Action<IServiceCollection> OnServices { get; set; } = services => { };

        public Action<LoadedPlugin<string, IReadOnlyList<string>>> OnPrepare { get; set; } = plugin => { };

        public Func<IReadOnlyList<Attribute>, AuthorizationPolicy?> OnAccessTo { get; set; } = attributes => null;

        public PluginLoader<ISamplePlugin, string, IReadOnlyList<string>> Loader()
        {
            return StartGrace is { } grace
                ? new PluginLoader<ISamplePlugin, string, IReadOnlyList<string>>(this) { HostedServiceStartGrace = grace }
                : new PluginLoader<ISamplePlugin, string, IReadOnlyList<string>>(this);
        }

        public override string ReadSection(JsonElement manifest, PluginIdentity identity)
        {
            OnReadSection(identity);
            return manifest.TryGetProperty("color", out JsonElement color) ? color.GetString()! : "none";
        }

        public override IReadOnlyList<string> Register(ISamplePlugin plugin, PluginManifest<string> manifest, IServiceCollection services)
        {
            Builder builder = new Builder(services);
            plugin.Configure(builder);
            OnServices(services);
            OnRegister(manifest);
            return builder.Notes;
        }

        public override AuthorizationPolicy? AccessTo(IReadOnlyList<Attribute> attributes)
        {
            return OnAccessTo(attributes);
        }

        public override void Prepare(LoadedPlugin<string, IReadOnlyList<string>> plugin)
        {
            OnPrepare(plugin);
        }

        private sealed class Builder(IServiceCollection services) : ISamplePluginBuilder
        {
            public IServiceCollection Services { get; } = services;

            public List<string> Notes { get; } = new List<string>();

            public void AddNote(string note)
            {
                Notes.Add(note);
            }
        }
    }
}
