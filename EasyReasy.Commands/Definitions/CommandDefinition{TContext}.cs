namespace EasyReasy.Commands
{
    /// <summary>
    /// A command's definition, with how to build the command from its arguments and the application's context.
    /// </summary>
    /// <typeparam name="TContext">What the application builds its commands from, such as its API client.</typeparam>
    public sealed class CommandDefinition<TContext> : CommandDefinition
    {
        /// <summary>
        /// Builds the command from its checked and converted arguments. A rule the definition cannot state is refused here
        /// (<see cref="CommandArguments.Refuse"/>), before the command runs.
        /// </summary>
        public required Func<CommandArguments, TContext, ICommand> Create { get; init; }

        /// <summary>
        /// The same command for a host whose context holds the one this command is built from, so that a CLI can list its own
        /// commands and the shared ones in one catalog.
        /// </summary>
        /// <typeparam name="TOuter">The host's context.</typeparam>
        /// <param name="inner">Takes this command's context out of the host's.</param>
        /// <returns>The definition over the host's context.</returns>
        public CommandDefinition<TOuter> Within<TOuter>(Func<TOuter, TContext> inner)
        {
            return new CommandDefinition<TOuter>
            {
                Command = Command,
                Summary = Summary,
                Offer = Offer,
                Effect = Effect,
                Positionals = Positionals,
                Flags = Flags,
                RequiresSomeFlag = RequiresSomeFlag,
                Create = (arguments, outer) => Create(arguments, inner(outer)),
            };
        }
    }
}
