namespace EasyReasy.Commands
{
    /// <summary>
    /// The arguments a command was given, checked against its definition and converted: every one known, every required one there,
    /// every value fitting its argument, whether or not the command reads it.
    /// </summary>
    public sealed class CommandArguments
    {
        private readonly CommandDefinition _definition;
        private readonly Dictionary<CommandArgument, object?> _values;

        /// <summary>
        /// Converts everything <paramref name="input"/> holds, in the definition's order, so of several values that do not fit the
        /// first one declared is the one refused. Done here rather than by the binder, so that no instance holds a value
        /// that does not fit.
        /// </summary>
        /// <exception cref="CommandException">If a value does not fit its argument.</exception>
        internal CommandArguments(CommandDefinition definition, CommandInput input, ICommandNaming naming)
        {
            _definition = definition;
            Naming = naming;
            _values = new Dictionary<CommandArgument, object?>();

            foreach (CommandArgument argument in definition.Arguments)
            {
                _values.Add(argument, argument.Convert(new GivenArgument(definition, argument, input, naming)));
            }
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
        /// <exception cref="InvalidOperationException">If the definition does not list the argument, which is a mistake in the command.</exception>
        public T Get<T>(ICommandArgument<T> argument)
        {
            return argument is CommandArgument declared && _values.TryGetValue(declared, out object? value)
                ? (T)value!
                : throw new InvalidOperationException(
                    $"'{_definition.Command}' reads the argument '{(argument as CommandArgument)?.Name}', which its definition does not list.");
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
