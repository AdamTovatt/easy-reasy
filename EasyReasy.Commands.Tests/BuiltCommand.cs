namespace EasyReasy.Commands.Tests
{
    /// <summary>
    /// A command that keeps the arguments it was built from, for a test to read.
    /// </summary>
    internal sealed class BuiltCommand : ICommand
    {
        public BuiltCommand(CommandArguments arguments)
        {
            Arguments = arguments;
        }

        public CommandArguments Arguments { get; }

        public Task<CommandResult> ExecuteAsync(CancellationToken cancellationToken)
        {
            return Task.FromResult(new CommandResult("{}"));
        }
    }
}
