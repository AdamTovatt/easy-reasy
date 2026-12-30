namespace EasyReasy.Commands
{
    /// <summary>
    /// The one form of an error about a call's arguments: what is wrong, then the usage line the host writes.
    /// </summary>
    internal static class ArgumentRefusal
    {
        public static CommandException For(CommandDefinition command, ICommandNaming naming, string reason)
        {
            return new CommandException($"{reason} Usage: {naming.Usage(command)}");
        }
    }
}
