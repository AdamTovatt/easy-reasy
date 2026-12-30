namespace EasyReasy.Commands
{
    /// <summary>
    /// What running a command does to the data behind it. Every command declares it, so that a client can ask before the
    /// calls that need asking about.
    /// </summary>
    public enum CommandEffect
    {
        /// <summary>
        /// Changes nothing.
        /// </summary>
        ReadOnly,

        /// <summary>
        /// Adds or changes something, without losing anything that cannot be put back.
        /// </summary>
        Changes,

        /// <summary>
        /// Removes or overwrites something that cannot be put back.
        /// </summary>
        Destructive,
    }
}
