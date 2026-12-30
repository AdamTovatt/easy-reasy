namespace EasyReasy.Commands
{
    /// <summary>
    /// Declares positional arguments. Keep the result in a static field above the definition that lists it, and read the
    /// argument through it (<see cref="CommandArguments.Get{T}"/>).
    /// </summary>
    public static class Positional
    {
        /// <summary>
        /// A positional taken as text.
        /// </summary>
        /// <param name="name">The name, e.g. <c>roomId</c>: shown in usage, and the property a tool call gives it as.</param>
        /// <returns>The argument.</returns>
        public static PositionalDefinition<string> Required(string name)
        {
            return Required(name, ArgumentTypes.Text);
        }

        /// <summary>
        /// A positional converted by <paramref name="type"/>.
        /// </summary>
        /// <typeparam name="T">What it is read as.</typeparam>
        /// <param name="name">The name, e.g. <c>roomId</c>: shown in usage, and the property a tool call gives it as.</param>
        /// <param name="type">How the value is converted.</param>
        /// <returns>The argument.</returns>
        public static PositionalDefinition<T> Required<T>(string name, ArgumentType<T> type)
        {
            return new PositionalDefinition<T>(name, ArgumentKind.Value, given => given.One(type));
        }

        /// <summary>
        /// A positional given one or more times, each value converted by <paramref name="type"/>. Only a command's last
        /// positional may repeat.
        /// </summary>
        /// <typeparam name="T">What each value is read as.</typeparam>
        /// <param name="name">The name of one value, e.g. <c>roomId</c>.</param>
        /// <param name="type">How each value is converted.</param>
        /// <returns>The argument.</returns>
        public static PositionalDefinition<IReadOnlyList<T>> Repeatable<T>(string name, ArgumentType<T> type)
        {
            return new PositionalDefinition<IReadOnlyList<T>>(name, ArgumentKind.Repeatable, given => given.All(type));
        }

        /// <summary>
        /// A positional naming a file on the machine the command runs on, to read or to write. A command taking one cannot be
        /// offered as a tool.
        /// </summary>
        /// <param name="name">The name, e.g. <c>path</c>.</param>
        /// <returns>The argument.</returns>
        public static PositionalDefinition<LocalPath> LocalPath(string name)
        {
            return new PositionalDefinition<LocalPath>(name, ArgumentKind.LocalPath, given => given.Path());
        }
    }
}
