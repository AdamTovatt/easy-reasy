namespace EasyReasy.Commands
{
    /// <summary>
    /// Everything about a command except how it is built (<see cref="CommandDefinition{TContext}"/>): the words that invoke it,
    /// what it takes, where it is offered and what it does to the data. Argument checking, usage lines, help and a tool's input
    /// schema are all read off this, so a command cannot take an argument its usage does not show.
    /// </summary>
    public abstract class CommandDefinition
    {
        private protected CommandDefinition()
        {
        }

        /// <summary>
        /// The words that invoke the command, separated by single spaces, e.g. <c>rooms rename</c>.
        /// </summary>
        public required string Command { get; init; }

        /// <summary>
        /// What the command does, shown in help and in a tool's description.
        /// </summary>
        public required string Summary { get; init; }

        /// <summary>
        /// Where the command is offered.
        /// </summary>
        public required CommandOffer Offer { get; init; }

        /// <summary>
        /// What running the command does to the data behind it.
        /// </summary>
        public required CommandEffect Effect { get; init; }

        /// <summary>
        /// The positional arguments, in order, all required. Only the last may repeat (<see cref="Positional.Repeatable{T}"/>).
        /// </summary>
        public IReadOnlyList<PositionalDefinition> Positionals { get; init; } = Array.Empty<PositionalDefinition>();

        /// <summary>
        /// The flags, in the order usage shows them.
        /// </summary>
        public IReadOnlyList<FlagDefinition> Flags { get; init; } = Array.Empty<FlagDefinition>();

        /// <summary>
        /// Whether at least one flag must be given, for a command whose every flag is a field to change, where none leaves
        /// nothing to do.
        /// </summary>
        public bool RequiresSomeFlag { get; init; }

        /// <summary>
        /// The words of <see cref="Command"/>.
        /// </summary>
        public IReadOnlyList<string> Words => Command.Split(' ');

        /// <summary>
        /// Whether the command is offered as a tool.
        /// </summary>
        public bool IsTool => Offer != CommandOffer.CommandLineOnly;

        /// <summary>
        /// Whether the command is offered in a CLI.
        /// </summary>
        public bool IsOnCommandLine => Offer != CommandOffer.ToolOnly;

        /// <summary>
        /// Every argument, the positionals first.
        /// </summary>
        internal IEnumerable<CommandArgument> Arguments => Positionals.Concat<CommandArgument>(Flags);
    }
}
