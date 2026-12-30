namespace EasyReasy.Commands
{
    /// <summary>
    /// How a CLI names commands: as the command line that runs them, the executable and the command's words, then its arguments.
    /// </summary>
    public sealed class CommandLineNaming : ICommandNaming
    {
        private readonly string _executable;
        private readonly OfferedCommands _commands;

        /// <summary>
        /// Initializes the naming.
        /// </summary>
        /// <param name="executable">What the CLI is run as, e.g. <c>app</c>.</param>
        /// <param name="commands">The commands the CLI offers (<see cref="CommandCatalog{TContext}.CommandLine"/>).</param>
        public CommandLineNaming(string executable, IReadOnlyList<CommandDefinition> commands)
        {
            _executable = executable;
            _commands = new OfferedCommands(commands);
        }

        /// <inheritdoc />
        /// <remarks>
        /// <c>app rooms rename &lt;roomId&gt; --name &lt;text&gt; [--tag &lt;tagId&gt;]... [--archived]</c>: what is in brackets
        /// may be left out, and <c>...</c> given again.
        /// </remarks>
        public string Usage(CommandDefinition command)
        {
            IEnumerable<string> positionals = command.Positionals.Select(positional =>
                positional.Kind == ArgumentKind.Repeatable ? $"<{positional.Name}>..." : $"<{positional.Name}>");

            IEnumerable<string> flags = command.Flags.Select(flag =>
            {
                string given = flag.Kind == ArgumentKind.Switch ? flag.Name : $"{flag.Name} <{flag.ValueName}>";

                if (flag.IsRequired)
                {
                    return given;
                }

                return flag.Kind == ArgumentKind.Repeatable ? $"[{given}]..." : $"[{given}]";
            });

            return string.Join(' ', new[] { _executable, command.Command }.Concat(positionals).Concat(flags));
        }

        /// <inheritdoc />
        public string Argument(CommandArgument argument)
        {
            return argument.Name;
        }

        /// <inheritdoc />
        public string ValueName(CommandArgument argument)
        {
            return argument.ValueName;
        }

        /// <inheritdoc />
        public string Call(string command, params CallArgument[] arguments)
        {
            CommandDefinition definition = _commands.Find(command);

            IEnumerable<string> given = arguments.SelectMany(argument =>
                new[] { OfferedCommands.FindArgument(definition, argument) is FlagDefinition ? argument.Name : null, argument.Value }.OfType<string>());

            return $"'{string.Join(' ', new[] { _executable, command }.Concat(given))}'";
        }
    }
}
