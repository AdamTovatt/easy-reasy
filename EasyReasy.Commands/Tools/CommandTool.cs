using System.Text.Json;

namespace EasyReasy.Commands
{
    /// <summary>
    /// One command as a tool. Made by <see cref="ToolHost{TContext}"/>, from commands the catalog has checked can be one.
    /// </summary>
    /// <typeparam name="TContext">What the command is built from.</typeparam>
    public sealed class CommandTool<TContext>
    {
        private readonly CommandDefinition<TContext> _command;
        private readonly ToolNaming _naming;

        internal CommandTool(CommandDefinition<TContext> command, ToolNaming naming)
        {
            _command = command;
            _naming = naming;
            Name = ToolNames.ForCommand(command);
            Description = Describe(command, naming);
            InputSchema = ToolSchema.For(command);
        }

        /// <summary>
        /// The tool's name: the command's words joined by underscores.
        /// </summary>
        public string Name { get; }

        /// <summary>
        /// The command's summary, a line saying so if it is destructive, and its usage as a tool call.
        /// </summary>
        public string Description { get; }

        /// <summary>
        /// The JSON schema of the tool's arguments.
        /// </summary>
        public JsonElement InputSchema { get; }

        /// <summary>
        /// What a call of the tool does to the data behind it.
        /// </summary>
        public CommandEffect Effect => _command.Effect;

        /// <summary>
        /// Runs a call of the tool as its command.
        /// </summary>
        /// <param name="arguments">The call's arguments by name, as the client sent them; none when null.</param>
        /// <param name="createContext">Makes what the command is built from. A failure of it is answered as the command's own is.</param>
        /// <param name="cancellationToken">The call's cancellation.</param>
        /// <returns>The command's answer, or its error.</returns>
        /// <exception cref="OperationCanceledException">
        /// If <paramref name="cancellationToken"/> was cancelled before the command started, or while it ran and the command stopped
        /// for it. One that runs to its end regardless is answered as usual, and a timeout of the command's own is a failure.
        /// </exception>
        public async Task<ToolCallOutcome> RunAsync(
            IEnumerable<KeyValuePair<string, JsonElement>>? arguments, Func<TContext> createContext, CancellationToken cancellationToken)
        {
            try
            {
                CommandInput input = ToolInput.Read(_command, arguments, _naming);
                ICommand command = CommandBinder.Bind(_command, input, _naming, createContext);
                // A command need not look at the token, and one that changes something must not start for a caller already gone.
                cancellationToken.ThrowIfCancellationRequested();
                return ToolCallOutcome.Succeeded(await command.ExecuteAsync(cancellationToken));
            }
            catch (Exception exception) when (!(exception is OperationCanceledException && cancellationToken.IsCancellationRequested))
            {
                // A timeout inside the command is an OperationCanceledException too, but not this call's: it is answered like
                // any other failure.
                return ToolCallOutcome.Failed(exception);
            }
        }

        // The effect is said in words as well, since a client may keep the hint a protocol carries it in from the model.
        private static string Describe(CommandDefinition command, ToolNaming naming)
        {
            string warning = command.Effect == CommandEffect.Destructive ? "Destructive: this cannot be undone.\n" : string.Empty;

            return $"{command.Summary}\n{warning}Usage: {naming.Usage(command)}";
        }
    }
}
