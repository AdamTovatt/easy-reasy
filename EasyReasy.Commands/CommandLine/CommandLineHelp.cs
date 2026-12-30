namespace EasyReasy.Commands
{
    /// <summary>
    /// The words that ask a CLI for help.
    /// </summary>
    internal static class CommandLineHelp
    {
        /// <summary>
        /// The first word that lists the commands, all of them or those of the group named after it.
        /// </summary>
        public const string Word = "help";

        /// <summary>
        /// Whether <paramref name="argument"/> asks for help wherever it stands.
        /// </summary>
        public static bool IsFlag(string argument)
        {
            return argument is "--help" or "-h";
        }
    }
}
