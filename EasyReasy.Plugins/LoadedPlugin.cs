namespace EasyReasy.Plugins
{
    /// <summary>A plugin the host loaded.</summary>
    /// <param name="Manifest">Its <c>plugin.json</c>.</param>
    /// <param name="Ui">Its part in the web UI; null when it has none.</param>
    /// <param name="Registrations">What it registered beyond its services; null when it has no server assembly.</param>
    /// <typeparam name="TSection">The host's own part of <c>plugin.json</c>.</typeparam>
    /// <typeparam name="TRegistrations">What a plugin registered beyond its services.</typeparam>
    public sealed record LoadedPlugin<TSection, TRegistrations>(PluginManifest<TSection> Manifest, PluginUi? Ui, TRegistrations? Registrations)
        where TSection : notnull
        where TRegistrations : class;
}
