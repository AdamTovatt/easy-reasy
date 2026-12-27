namespace EasyReasy.Plugins
{
    /// <summary>A plugin that has registered what it adds.</summary>
    /// <param name="Manifest">Its <c>plugin.json</c>.</param>
    /// <param name="Registrations">What it registered beyond its services.</param>
    /// <typeparam name="TSection">The host's own part of <c>plugin.json</c>.</typeparam>
    /// <typeparam name="TRegistrations">What a plugin registered beyond its services.</typeparam>
    public sealed record RegisteredPlugin<TSection, TRegistrations>(PluginManifest<TSection> Manifest, TRegistrations Registrations)
        where TSection : notnull
        where TRegistrations : class;
}
