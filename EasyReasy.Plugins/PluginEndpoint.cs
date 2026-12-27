namespace EasyReasy.Plugins
{
    /// <summary>
    /// Metadata of every endpoint of a plugin's controllers, whatever the controller declares, for a host to apply a rule of
    /// its own to them all, such as who may call them. The library adds no rule: they are guarded by what they declare and by the host's authorization, its fallback policy included.
    /// </summary>
    /// <param name="PluginId">The plugin whose endpoint it is.</param>
    public sealed record PluginEndpoint(string PluginId);
}
