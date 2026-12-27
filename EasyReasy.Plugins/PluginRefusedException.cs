namespace EasyReasy.Plugins
{
    /// <summary>A plugin the host will not load; the message says why, as a sentence.</summary>
    public sealed class PluginRefusedException : Exception
    {
        /// <summary>Refuses a plugin because of <paramref name="message"/>, a sentence.</summary>
        public PluginRefusedException(string message)
            : base(message)
        {
        }

        /// <summary>Refuses a plugin because of <paramref name="message"/>, a sentence, which <paramref name="innerException"/> led to.</summary>
        public PluginRefusedException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }
}
