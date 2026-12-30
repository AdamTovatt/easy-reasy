namespace EasyReasy.Commands
{
    /// <summary>
    /// The arguments a command was given, checked against its definition: every one known, every required one there. Each is
    /// converted when it is read, and one that does not fit is refused naming the argument and the usage.
    /// </summary>
    public sealed class CommandArguments
    {
        private readonly CommandDefinition _definition;
        private readonly CommandInput _input;

        internal CommandArguments(CommandDefinition definition, CommandInput input, ICommandNaming naming)
        {
            _definition = definition;
            _input = input;
            Naming = naming;
        }

        /// <summary>
        /// How the host the command runs in names commands and arguments, for a message that points at one.
        /// </summary>
        public ICommandNaming Naming { get; }

        /// <summary>
        /// The command's usage line, as its host writes it.
        /// </summary>
        public string Usage => Naming.Usage(_definition);

        /// <summary>
        /// Reads <paramref name="argument"/>: null for an optional flag that was not given, and an empty list for a repeatable one.
        /// </summary>
        /// <typeparam name="T">What the argument is read as.</typeparam>
        /// <param name="argument">An argument the command's definition lists.</param>
        /// <returns>The value.</returns>
        /// <exception cref="CommandException">If what was given does not fit.</exception>
        /// <exception cref="InvalidOperationException">If the definition does not list the argument, which is a mistake in the command.</exception>
        public T Get<T>(ICommandArgument<T> argument)
        {
            CommandArgument declared = _definition.Arguments.FirstOrDefault(candidate => ReferenceEquals(candidate, argument))
                ?? throw new InvalidOperationException(
                    $"'{_definition.Command}' reads the argument '{(argument as CommandArgument)?.Name}', which its definition does not list.");

            return argument.Read(new GivenArgument(this, declared, _input));
        }

        /// <summary>
        /// A refusal of the arguments, for a rule the definition cannot state, such as two flags that exclude each other. Name
        /// an argument in it with <see cref="Naming"/>.
        /// </summary>
        /// <param name="reason">What is wrong, as a sentence.</param>
        /// <returns>The exception to throw, its message ending in the usage line.</returns>
        public CommandException Refuse(string reason)
        {
            return ArgumentRefusal.For(_definition, Naming, reason);
        }
    }
}
