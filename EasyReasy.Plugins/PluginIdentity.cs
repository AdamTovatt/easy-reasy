namespace EasyReasy.Plugins
{
    /// <summary>What identifies a plugin: the id, name and version its <c>plugin.json</c> gives, and the folder it is in.</summary>
    /// <param name="Id">What it is called everywhere, in lowercase letters, digits and hyphens. The folder's name means nothing.</param>
    /// <param name="Name">What people call it.</param>
    /// <param name="Version">Its version, for people to read.</param>
    /// <param name="Folder">Its folder's full path, with every link on the way resolved, so a link changed later is not followed.</param>
    public sealed record PluginIdentity(string Id, string Name, string Version, string Folder);
}
