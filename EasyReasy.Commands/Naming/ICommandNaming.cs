namespace EasyReasy.Commands
{
    /// <summary>
    /// How a host names commands and their arguments to whoever runs them: a CLI as a command line
    /// (<see cref="CommandLineNaming"/>), an agent's host as a tool call (<see cref="ToolNaming"/>). A command never spells one
    /// itself, so what it says reads right wherever it runs.
    /// </summary>
    public interface ICommandNaming
    {
        /// <summary>
        /// The usage line of <paramref name="command"/>: how a call of it is written, with what it takes.
        /// </summary>
        /// <param name="command">The command.</param>
        /// <returns>The usage line.</returns>
        string Usage(CommandDefinition command);

        /// <summary>
        /// An argument's name as the caller gives it: <c>--name</c> on a command line, <c>name</c> in a tool call.
        /// </summary>
        /// <param name="argument">The argument.</param>
        /// <returns>The name.</returns>
        string Argument(CommandArgument argument);

        /// <summary>
        /// What an argument's value is to the caller, e.g. <c>text</c>. Only a body's differs between hosts.
        /// </summary>
        /// <param name="argument">The argument.</param>
        /// <returns>What the value is.</returns>
        string ValueName(CommandArgument argument);

        /// <summary>
        /// A call of another command, for a message that tells the reader to make it, written as the reader would make it.
        /// </summary>
        /// <param name="command">The command's words, e.g. <c>rooms list</c>.</param>
        /// <param name="arguments">What to give it, in the order the command declares them.</param>
        /// <returns>The call.</returns>
        /// <exception cref="InvalidOperationException">
        /// If the host does not offer the command, or it does not take the arguments: a message pointing at a call nobody can
        /// make is a mistake in the message.
        /// </exception>
        string Call(string command, params CallArgument[] arguments);
    }
}
