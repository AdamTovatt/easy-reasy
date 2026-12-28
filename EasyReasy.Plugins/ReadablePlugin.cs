namespace EasyReasy.Plugins
{
    /// <summary>A folder whose <c>plugin.json</c> is valid and for this host.</summary>
    /// <param name="Manifest">What it says.</param>
    /// <typeparam name="TSection">The host's own part of <c>plugin.json</c>.</typeparam>
    public sealed record ReadablePlugin<TSection>(PluginManifest<TSection> Manifest) : PluginCandidate<TSection>
        where TSection : notnull
    {
        /// <inheritdoc/>
        public override string Folder => Manifest.Folder;

        /// <inheritdoc/>
        public override string? Id => Manifest.Id;

        /// <inheritdoc/>
        public override string? Version => Manifest.Version;

        internal override PluginManifest<TSection> RequireManifest()
        {
            return Manifest;
        }

        internal override SkippedPlugin SkippedFor(string reason)
        {
            return new SkippedPlugin { Folder = Folder, Id = Id, Name = Manifest.Name, Version = Version, Reason = reason };
        }
    }
}
