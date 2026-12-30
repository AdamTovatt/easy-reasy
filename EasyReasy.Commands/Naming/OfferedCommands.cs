namespace EasyReasy.Commands
{
    /// <summary>
    /// The commands a message may point at: those the message's own host offers.
    /// </summary>
    internal sealed class OfferedCommands
    {
        private readonly IReadOnlyList<CommandDefinition> _commands;

        public OfferedCommands(IReadOnlyList<CommandDefinition> commands)
        {
            _commands = commands;
        }

        public CommandDefinition Find(string command)
        {
            return _commands.SingleOrDefault(offered => offered.Command == command)
                ?? throw new InvalidOperationException($"'{command}' is not offered here, so no message may point at it.");
        }

        public static CommandArgument FindArgument(CommandDefinition command, CallArgument given)
        {
            CommandArgument argument = command.Arguments.FirstOrDefault(argument => argument.Name == given.Name)
                ?? throw new InvalidOperationException($"A message's call of '{command.Command}' gives '{given.Name}', which it does not take.");

            return (argument.Kind == ArgumentKind.Switch) == (given.Value == null)
                ? argument
                : throw new InvalidOperationException(
                    $"A message's call of '{command.Command}' gives '{given.Name}' {(given.Value == null ? "without" : "with")} a value.");
        }
    }
}
