namespace EasyReasy.Commands
{
    /// <summary>
    /// A command built from its arguments, ready to run.
    /// </summary>
    public interface ICommand
    {
        /// <summary>
        /// Runs the command. A failure is thrown, not returned: a <see cref="CommandException"/> for one written for whoever
        /// runs the command.
        /// </summary>
        /// <param name="cancellationToken">Cancels the command.</param>
        /// <returns>What the command answers.</returns>
        Task<CommandResult> ExecuteAsync(CancellationToken cancellationToken);
    }
}
