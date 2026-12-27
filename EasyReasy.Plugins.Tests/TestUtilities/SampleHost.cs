using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using SampleContract;

namespace EasyReasy.Plugins.Tests.TestUtilities
{
    /// <summary>A host whose section of <c>plugin.json</c> is a color and whose plugins register notes. The actions are given what each step is.</summary>
    public sealed class SampleHost : PluginHost<ISamplePlugin, string, IReadOnlyList<string>>
    {
        public override int Api => 2;

        public override string FolderSetting => "SAMPLE_PLUGINS";

        public override IEnumerable<string> SharedAssemblies => FrameworkAssemblies.NamesIn(typeof(SampleHost).Assembly);

        public Action<PluginIdentity> OnReadSection { get; set; } = identity => { };

        public Action<PluginManifest<string>> OnRegister { get; set; } = manifest => { };

        public Action<LoadedPlugin<string, IReadOnlyList<string>>> OnPrepare { get; set; } = plugin => { };

        public override string ReadSection(JsonElement manifest, PluginIdentity identity)
        {
            OnReadSection(identity);
            return manifest.TryGetProperty("color", out JsonElement color) ? color.GetString()! : "none";
        }

        public override IReadOnlyList<string> Register(ISamplePlugin plugin, PluginManifest<string> manifest, IServiceCollection services)
        {
            Builder builder = new Builder(services);
            plugin.Configure(builder);
            OnRegister(manifest);
            return builder.Notes;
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
