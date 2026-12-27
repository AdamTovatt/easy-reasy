namespace EasyReasy.Plugins
{
    /// <summary>A plugin's <c>plugin.json</c>, valid and for this host.</summary>
    /// <param name="Identity">Which plugin it is.</param>
    /// <param name="ServerAssemblyPath">The full path of its server assembly; null when it has none.</param>
    /// <param name="Section">The host's own part of it.</param>
    /// <typeparam name="TSection">The host's own part of <c>plugin.json</c>.</typeparam>
    public sealed record PluginManifest<TSection>(PluginIdentity Identity, string? ServerAssemblyPath, TSection Section)
        where TSection : notnull
    {
        /// <inheritdoc cref="PluginIdentity.Id"/>
        public string Id => Identity.Id;

        /// <inheritdoc cref="PluginIdentity.Name"/>
        public string Name => Identity.Name;

        /// <inheritdoc cref="PluginIdentity.Version"/>
        public string Version => Identity.Version;

        /// <inheritdoc cref="PluginIdentity.Folder"/>
        public string Folder => Identity.Folder;
    }
}
