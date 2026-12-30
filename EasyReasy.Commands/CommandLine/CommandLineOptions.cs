namespace EasyReasy.Commands
{
    /// <summary>
    /// What a CLI says of itself.
    /// </summary>
    public sealed class CommandLineOptions
    {
        /// <summary>
        /// What the CLI is run as, e.g. <c>app</c>: the first word of every usage line.
        /// </summary>
        public required string Executable { get; init; }

        /// <summary>
        /// What the CLI is for, shown first in help.
        /// </summary>
        public required string About { get; init; }
    }
}
