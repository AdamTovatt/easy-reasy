namespace EasyReasy.Commands
{
    /// <summary>
    /// Where a command is offered. Every command declares it, so none is offered, or held back, without that being decided.
    /// </summary>
    public enum CommandOffer
    {
        /// <summary>
        /// Both in a CLI and as a tool.
        /// </summary>
        CommandLineAndTool,

        /// <summary>
        /// In a CLI alone: the command needs something only the caller's machine has, such as a file or a password prompt.
        /// </summary>
        CommandLineOnly,

        /// <summary>
        /// As a tool alone, such as a command that answers with a file's content (<see cref="CommandResult.File"/>), which a
        /// terminal cannot show.
        /// </summary>
        ToolOnly,
    }
}
