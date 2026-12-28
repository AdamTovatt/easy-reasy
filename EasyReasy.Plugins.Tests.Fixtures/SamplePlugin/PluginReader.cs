namespace SamplePlugin
{
    /// <summary>A class of the plugin's whose constructor takes a service, or all of a type as an <see cref="IEnumerable{T}"/>.</summary>
    public sealed class PluginReader<T>(T read)
    {
        public T Read { get; } = read;
    }
}
