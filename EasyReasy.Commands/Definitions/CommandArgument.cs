namespace EasyReasy.Commands
{
    /// <summary>
    /// One argument a command declares: a <see cref="PositionalDefinition"/> or a <see cref="FlagDefinition"/>. Made by
    /// <see cref="Positional"/> and <see cref="Flag"/>, and read through the same instance
    /// (<see cref="CommandArguments.Get{T}"/>).
    /// </summary>
    public abstract class CommandArgument
    {
        private protected CommandArgument(string name, string valueName, ArgumentKind kind, bool isRequired)
        {
            Name = name;
            ValueName = valueName;
            Kind = kind;
            IsRequired = isRequired;
        }

        /// <summary>
        /// The name as declared: a flag's with its dashes, e.g. <c>--name</c>.
        /// </summary>
        public string Name { get; }

        /// <summary>
        /// What the value is, shown in usage lines, e.g. <c>text</c>. A positional's is its name.
        /// </summary>
        public string ValueName { get; }

        /// <summary>
        /// How the argument is given.
        /// </summary>
        internal ArgumentKind Kind { get; }

        /// <summary>
        /// Whether the command cannot run without it.
        /// </summary>
        public bool IsRequired { get; }

        /// <summary>
        /// Converts what was given for the argument: to a <c>T</c>, for an <see cref="ICommandArgument{T}"/>.
        /// </summary>
        internal abstract object? Convert(GivenArgument given);
    }
}
