namespace EasyReasy.Commands
{
    /// <summary>
    /// Hosts a catalog's commands in a CLI: finds the command a command line names, runs it, and prints its JSON to standard
    /// output or its error to standard error. Help is JSON too, read off the definitions.
    /// </summary>
    /// <typeparam name="TContext">What the commands are built from.</typeparam>
    public sealed class CommandLineHost<TContext>
    {
        // What a shell reports for a program ended by Ctrl+C: 128 and SIGINT's number.
        private const int Cancelled = 130;

        private readonly IReadOnlyList<CommandDefinition<TContext>> _commands;
        private readonly CommandLineOptions _options;
        private readonly CommandLineNaming _naming;

        /// <summary>
        /// Initializes a host of the commands <paramref name="catalog"/> offers in a CLI.
        /// </summary>
        /// <param name="catalog">The commands.</param>
        /// <param name="options">What the CLI says of itself.</param>
        public CommandLineHost(CommandCatalog<TContext> catalog, CommandLineOptions options)
        {
            _commands = catalog.CommandLine;
            _options = options;
            _naming = new CommandLineNaming(options.Executable, _commands);
        }

        /// <summary>
        /// Runs the command <paramref name="args"/> name.
        /// </summary>
        /// <param name="args">The command line, without the executable.</param>
        /// <param name="createContext">Makes what the command is built from; not called for help. A failure of it is printed as the command's own is.</param>
        /// <param name="output">Where the command's JSON is printed: standard output.</param>
        /// <param name="error">Where an error is printed, on one line: standard error.</param>
        /// <param name="cancellationToken">Cancels the command, for the user's Ctrl+C.</param>
        /// <returns>
        /// The process's exit code: 0, 1 for a failure, or 130 with nothing printed if the command stopped because
        /// <paramref name="cancellationToken"/> was cancelled.
        /// </returns>
        public async Task<int> RunAsync(
            IReadOnlyList<string> args, Func<TContext> createContext, TextWriter output, TextWriter error, CancellationToken cancellationToken)
        {
            try
            {
                ICommand command = CreateCommand(args, createContext);

                // A command need not look at the token, and one that changes something must not start for a caller already gone.
                cancellationToken.ThrowIfCancellationRequested();
                CommandResult result = await command.ExecuteAsync(cancellationToken);

                if (result.File != null)
                {
                    // Refused rather than dropped without a word.
                    throw new InvalidOperationException(
                        $"The command answered with a file, {result.File.Name}, which the CLI cannot print; only a tool call carries one.");
                }

                await output.WriteLineAsync(result.Json);
                return 0;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // Whoever cancelled knows. Without that, a timeout or a call cancelled by anything else is a failure, reported
                // below. After it, every cancellation counts as theirs: the exception often carries a token linked to this one,
                // which cannot be told from a timeout's own, and a user who has asked to stop needs neither explained.
                return Cancelled;
            }
            catch (Exception exception)
            {
                await error.WriteLineAsync(ErrorLine.For(exception));
                return 1;
            }
        }

        /// <summary>
        /// Builds the command <paramref name="args"/> name, without running it.
        /// </summary>
        /// <param name="args">The command line, without the executable.</param>
        /// <param name="createContext">Makes what the command is built from; not called for help.</param>
        /// <returns>The command.</returns>
        /// <exception cref="CommandException">If the arguments name no command, or do not fit the one they name.</exception>
        public ICommand CreateCommand(IReadOnlyList<string> args, Func<TContext> createContext)
        {
            if (args.Count == 0 || args[0] == CommandLineHelp.Word || CommandLineHelp.IsFlag(args[0]))
            {
                return new HelpCommand(_options.About, args.Count > 1 ? Group(args[1]) : _commands, _naming);
            }

            // The longest match, so a group's own command and its subcommands cannot shadow each other.
            CommandDefinition<TContext> command = _commands
                .Where(candidate => candidate.Words.SequenceEqual(args.Take(candidate.Words.Count), StringComparer.Ordinal))
                .MaxBy(candidate => candidate.Words.Count) ?? throw NoCommand(args[0]);

            string[] rest = args.Skip(command.Words.Count).ToArray();

            return rest.Any(CommandLineHelp.IsFlag)
                ? new HelpCommand(_options.About, new[] { command }, _naming)
                : CommandBinder.Bind(command, CommandLineInput.Read(command, rest, _naming), _naming, createContext);
        }

        private CommandException NoCommand(string word)
        {
            IReadOnlyList<CommandDefinition> group = GroupOrEmpty(word);

            return group.Count == 0
                ? new CommandException($"Unknown command '{word}'. Run '{_options.Executable} {CommandLineHelp.Word}'.")
                : new CommandException(
                    $"'{_options.Executable} {word}' needs one of: {string.Join(", ", group.Select(command => command.Words[^1]))}. "
                    + $"Run '{_options.Executable} {CommandLineHelp.Word} {word}'.");
        }

        private IReadOnlyList<CommandDefinition> Group(string word)
        {
            IReadOnlyList<CommandDefinition> commands = GroupOrEmpty(word);

            return commands.Count > 0
                ? commands
                : throw new CommandException($"No commands under '{word}'. Run '{_options.Executable} {CommandLineHelp.Word}'.");
        }

        private IReadOnlyList<CommandDefinition> GroupOrEmpty(string word)
        {
            return _commands.Where(command => command.Words[0] == word).ToArray();
        }
    }
}
