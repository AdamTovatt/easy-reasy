namespace EasyReasy.Plugins
{
    /// <summary>
    /// A plugin's part in the web UI: its <c>ui</c> folder, which is all of it that is served, at an address holding a hash of
    /// everything in it, so a browser may keep each file for good.
    /// </summary>
    /// <param name="PluginId">The plugin it is part of.</param>
    /// <param name="Folder">The <c>ui</c> folder's full path.</param>
    /// <param name="Hash">Of the names and contents of every file in it, as 32 hexadecimal digits.</param>
    /// <param name="HasStylesheet">Whether it has a <see cref="StylesheetFileName"/> beside its <see cref="ModuleFileName"/>.</param>
    public sealed record PluginUi(string PluginId, string Folder, string Hash, bool HasStylesheet)
    {
        /// <summary>The module a plugin with a part in the web UI has in its <c>ui</c> folder.</summary>
        public const string ModuleFileName = "plugin.js";

        /// <summary>The stylesheet it may have beside it.</summary>
        public const string StylesheetFileName = "plugin.css";

        /// <summary>Where the folder is served.</summary>
        public string RequestPath => $"/plugins/{PluginId}/{Hash}";

        /// <summary>Where its module is served.</summary>
        public string ModuleAddress => $"{RequestPath}/{ModuleFileName}";

        /// <summary>Where its stylesheet is served; null when it has none.</summary>
        public string? StylesheetAddress => HasStylesheet ? $"{RequestPath}/{StylesheetFileName}" : null;
    }
}
