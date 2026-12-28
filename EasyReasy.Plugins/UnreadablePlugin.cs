namespace EasyReasy.Plugins
{
    /// <summary>A folder whose <c>plugin.json</c> is missing, malformed or for another host.</summary>
    /// <param name="Skipped">Why, with what the file says the plugin is all the same.</param>
    /// <typeparam name="TSection">The host's own part of <c>plugin.json</c>.</typeparam>
    public sealed record UnreadablePlugin<TSection>(SkippedPlugin Skipped) : PluginCandidate<TSection>
        where TSection : notnull
    {
        /// <inheritdoc/>
        public override string Folder => Skipped.Folder;

        /// <inheritdoc/>
        public override string? Id => Skipped.Id;

        /// <inheritdoc/>
        public override string? Version => Skipped.Version;

        internal override PluginManifest<TSection> RequireManifest()
        {
            throw new PluginRefusedException(Skipped.Reason);
        }

        internal override SkippedPlugin SkippedFor(string reason)
        {
            return Skipped with { Reason = reason };
        }
    }
}
