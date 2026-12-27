namespace EasyReasy.Plugins
{
    /// <summary>
    /// A folder that should hold a plugin, as far as its <c>plugin.json</c> says: a <see cref="ReadablePlugin{TSection}"/> or an
    /// <see cref="UnreadablePlugin{TSection}"/>.
    /// </summary>
    /// <typeparam name="TSection">The host's own part of <c>plugin.json</c>.</typeparam>
    public abstract record PluginCandidate<TSection>
        where TSection : notnull
    {
        private protected PluginCandidate()
        {
        }

        /// <inheritdoc cref="PluginIdentity.Folder"/>
        public abstract string Folder { get; }

        /// <summary>The plugin's id; null when the file names no valid one.</summary>
        public abstract string? Id { get; }

        /// <summary>The plugin's version; null when the file names none.</summary>
        public abstract string? Version { get; }

        /// <summary>The plugin as one skipped for <paramref name="reason"/>.</summary>
        internal abstract SkippedPlugin SkippedFor(string reason);
    }
}
