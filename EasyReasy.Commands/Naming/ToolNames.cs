namespace EasyReasy.Commands
{
    /// <summary>
    /// What a command and its arguments are called as a tool. One place, so the name a tool is listed under, its schema, the
    /// arguments it is called with and its usage line cannot disagree.
    /// </summary>
    public static class ToolNames
    {
        /// <summary>
        /// The tool's name: the command's words joined by underscores, <c>rooms_rename</c>.
        /// </summary>
        /// <param name="command">The command.</param>
        /// <returns>The name.</returns>
        public static string ForCommand(CommandDefinition command)
        {
            return command.Command.Replace(' ', '_');
        }

        /// <summary>
        /// The property an argument is given as: a positional's name, or a flag's without its dashes.
        /// </summary>
        /// <param name="argument">The argument.</param>
        /// <returns>The property's name.</returns>
        public static string ForArgument(CommandArgument argument)
        {
            return argument.Name.TrimStart('-');
        }
    }
}
