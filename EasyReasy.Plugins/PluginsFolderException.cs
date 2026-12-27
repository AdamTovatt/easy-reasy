namespace EasyReasy.Plugins
{
    /// <summary>The plugins folder could not be read, so what plugins there are is not known.</summary>
    public sealed class PluginsFolderException : Exception
    {
        internal PluginsFolderException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }
}
