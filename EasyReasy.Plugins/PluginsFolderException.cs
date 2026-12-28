namespace EasyReasy.Plugins
{
    /// <summary>Thrown when the plugins folder cannot be read, which says nothing about whether it holds plugins.</summary>
    public sealed class PluginsFolderException : Exception
    {
        internal PluginsFolderException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }
}
