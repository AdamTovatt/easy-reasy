namespace EasyReasy.Commands
{
    /// <summary>
    /// Checks what a call gave against the command's definition and builds the command. The same for every host: a front end
    /// has already turned its own syntax into a <see cref="CommandInput"/>.
    /// </summary>
    internal static class CommandBinder
    {
        public static ICommand Bind<TContext>(CommandDefinition<TContext> command, CommandInput input, ICommandNaming naming, Func<TContext> createContext)
        {
            foreach (FlagDefinition flag in command.Flags.Where(flag => flag.IsRequired && !input.IsGiven(flag)))
            {
                throw ArgumentRefusal.For(command, naming, $"Missing {naming.Argument(flag)} <{naming.ValueName(flag)}>.");
            }

            if (input.HasExcessPositional || command.Positionals.Any(positional => input.ValuesOf(positional).Count == 0))
            {
                throw ArgumentRefusal.For(command, naming, "Wrong number of arguments.");
            }

            if (command.RequiresSomeFlag && !command.Flags.Any(input.IsGiven))
            {
                throw ArgumentRefusal.For(command, naming, "Give at least one field to set.");
            }

            CommandArguments arguments = new CommandArguments(command, input, naming);

            return command.Create(arguments, createContext());
        }
    }
}
