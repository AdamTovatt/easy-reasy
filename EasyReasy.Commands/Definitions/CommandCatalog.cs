using System.Text.RegularExpressions;

namespace EasyReasy.Commands
{
    /// <summary>
    /// An application's commands, checked when the catalog is made: a mistake in any definition stops the application at
    /// startup, with every mistake in one message.
    /// </summary>
    /// <remarks>
    /// The rules of a CLI and of tools are checked here rather than by their hosts, so that an application which makes only one
    /// of the hosts still learns of a command the other could not offer.
    /// </remarks>
    /// <typeparam name="TContext">What the commands are built from.</typeparam>
    public sealed class CommandCatalog<TContext>
    {
        // What the clients that hand tools to a model accept as a tool's name and as a property's.
        private static readonly Regex ToolIdentifier = new Regex("^[a-zA-Z0-9_-]{1,64}\\z");

        /// <summary>
        /// Initializes a catalog of <paramref name="commands"/>.
        /// </summary>
        /// <param name="commands">The commands, in the order help lists them.</param>
        /// <exception cref="InvalidOperationException">If a definition cannot be offered as it is declared.</exception>
        public CommandCatalog(IEnumerable<CommandDefinition<TContext>> commands)
        {
            All = commands.ToArray();

            List<string> errors = All.SelectMany(Check).Concat(CheckNamesAreDistinct(All)).ToList();
            if (errors.Count > 0)
            {
                throw new InvalidOperationException(
                    $"The commands cannot be offered as they are defined:{string.Concat(errors.Select(error => $"{Environment.NewLine}  - {error}"))}");
            }

            CommandLine = All.Where(command => command.IsOnCommandLine).ToArray();
            Tools = All.Where(command => command.IsTool).ToArray();
        }

        /// <summary>
        /// Every command.
        /// </summary>
        public IReadOnlyList<CommandDefinition<TContext>> All { get; }

        /// <summary>
        /// The commands offered in a CLI.
        /// </summary>
        public IReadOnlyList<CommandDefinition<TContext>> CommandLine { get; }

        /// <summary>
        /// The commands offered as tools.
        /// </summary>
        public IReadOnlyList<CommandDefinition<TContext>> Tools { get; }

        private static IEnumerable<string> Check(CommandDefinition command)
        {
            if (command.Words.Any(word => word.Length == 0 || word.StartsWith('-') || word.Any(char.IsWhiteSpace)))
            {
                yield return $"'{command.Command}' is not words separated by single spaces, none starting with '-'.";
            }

            if (command.IsOnCommandLine && command.Words[0] == CommandLineHelp.Word)
            {
                yield return $"'{command.Command}' cannot be reached: '{CommandLineHelp.Word}' lists the commands.";
            }

            if (command.IsTool && !ToolIdentifier.IsMatch(ToolNames.ForCommand(command)))
            {
                yield return $"'{command.Command}' makes the tool name '{ToolNames.ForCommand(command)}', which is not 1 to 64 letters, digits, '_' and '-'.";
            }

            if (command.Arguments.Any(argument => argument is null))
            {
                // What a static field holds until its initializer has run, which is in the order the fields are written.
                yield return $"'{command.Command}' lists an argument that is null: declare the argument's static field above the definition.";
                yield break;
            }

            foreach (FlagDefinition flag in command.Flags.Where(flag => !flag.Name.StartsWith("--", StringComparison.Ordinal) || flag.Name.Length == 2))
            {
                yield return $"'{command.Command}' has the flag '{flag.Name}', which does not start with '--' and a name.";
            }

            foreach (PositionalDefinition positional in command.Positionals.Where(positional => positional.Name.StartsWith('-')))
            {
                yield return $"'{command.Command}' has the positional '{positional.Name}', which is named as a flag.";
            }

            foreach (PositionalDefinition positional in command.Positionals.SkipLast(1).Where(positional => positional.Kind == ArgumentKind.Repeatable))
            {
                yield return $"'{command.Command}' repeats '{positional.Name}', which is not its last positional.";
            }

            // One name for two arguments: as the properties of a tool call where there is one, else as declared.
            foreach (string name in Repeated(command.Arguments.Select(argument => command.IsTool ? ToolNames.ForArgument(argument) : argument.Name)))
            {
                yield return $"'{command.Command}' has more than one argument named '{name}'.";
            }

            if (!command.IsTool)
            {
                yield break;
            }

            foreach (CommandArgument argument in command.Arguments.Where(argument => !ToolIdentifier.IsMatch(ToolNames.ForArgument(argument))))
            {
                yield return $"'{command.Command}' is offered as a tool, whose property '{ToolNames.ForArgument(argument)}' is not 1 to 64 letters, digits, '_' and '-'.";
            }

            // A tool runs on the server, which has none of the caller's files: a path would name one of the server's.
            foreach (CommandArgument argument in command.Arguments.Where(argument => argument.Kind == ArgumentKind.LocalPath))
            {
                yield return $"'{command.Command}' takes a path on the caller's machine ({argument.Name}), so it cannot be offered as a tool.";
            }
        }

        private static IEnumerable<string> CheckNamesAreDistinct(IReadOnlyList<CommandDefinition> commands)
        {
            HashSet<string> repeated = Repeated(commands.Select(command => command.Command)).ToHashSet(StringComparer.Ordinal);

            foreach (string command in repeated)
            {
                yield return $"'{command}' is defined more than once.";
            }

            foreach (string tool in Repeated(commands.Where(command => command.IsTool && !repeated.Contains(command.Command)).Select(ToolNames.ForCommand)))
            {
                yield return $"More than one command makes the tool name '{tool}'.";
            }
        }

        private static IEnumerable<string> Repeated(IEnumerable<string> names)
        {
            return names.GroupBy(name => name, StringComparer.Ordinal).Where(group => group.Count() > 1).Select(group => group.Key);
        }
    }
}
