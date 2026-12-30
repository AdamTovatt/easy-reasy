namespace EasyReasy.Commands
{
    /// <summary>
    /// Declares flags. Keep the result in a static field above the definition that lists it, and read the flag through it
    /// (<see cref="CommandArguments.Get{T}"/>).
    /// </summary>
    public static class Flag
    {
        /// <summary>
        /// The name of the flag that takes a command's request body (<see cref="Body"/>).
        /// </summary>
        public const string BodyName = "--body";

        /// <summary>
        /// A flag taken as text that the command cannot run without.
        /// </summary>
        /// <param name="name">The flag with its dashes, e.g. <c>--name</c>.</param>
        /// <param name="valueName">What the value is, shown in usage, e.g. <c>text</c>.</param>
        /// <returns>The flag.</returns>
        public static FlagDefinition<string> Required(string name, string valueName)
        {
            return Required(name, valueName, ArgumentTypes.Text);
        }

        /// <summary>
        /// A flag converted by <paramref name="type"/> that the command cannot run without.
        /// </summary>
        /// <typeparam name="T">What it is read as.</typeparam>
        /// <param name="name">The flag with its dashes, e.g. <c>--name</c>.</param>
        /// <param name="valueName">What the value is, shown in usage, e.g. <c>roomId</c>.</param>
        /// <param name="type">How the value is converted.</param>
        /// <returns>The flag.</returns>
        public static FlagDefinition<T> Required<T>(string name, string valueName, ArgumentType<T> type)
        {
            return new FlagDefinition<T>(name, valueName, ArgumentKind.Value, isRequired: true, given => given.One(type));
        }

        /// <summary>
        /// An optional flag taken as text; null when it was not given.
        /// </summary>
        /// <param name="name">The flag with its dashes, e.g. <c>--name</c>.</param>
        /// <param name="valueName">What the value is, shown in usage, e.g. <c>text</c>.</param>
        /// <returns>The flag.</returns>
        public static FlagDefinition<string?> Optional(string name, string valueName)
        {
            return new FlagDefinition<string?>(
                name, valueName, ArgumentKind.Value, isRequired: false, given => given.IsGiven ? given.One(ArgumentTypes.Text) : null);
        }

        /// <summary>
        /// An optional flag converted by <paramref name="type"/>; null when it was not given.
        /// </summary>
        /// <typeparam name="T">What it is read as when given.</typeparam>
        /// <param name="name">The flag with its dashes, e.g. <c>--page</c>.</param>
        /// <param name="valueName">What the value is, shown in usage, e.g. <c>number</c>.</param>
        /// <param name="type">How the value is converted.</param>
        /// <returns>The flag.</returns>
        public static FlagDefinition<T?> Optional<T>(string name, string valueName, ArgumentType<T> type)
            where T : struct
        {
            return new FlagDefinition<T?>(
                name, valueName, ArgumentKind.Value, isRequired: false, given => given.IsGiven ? given.One(type) : null);
        }

        /// <summary>
        /// A flag that may be given any number of times, each value taken as text; empty when it was not given.
        /// </summary>
        /// <param name="name">The flag with its dashes, e.g. <c>--tag</c>.</param>
        /// <param name="valueName">What one value is, shown in usage, e.g. <c>text</c>.</param>
        /// <returns>The flag.</returns>
        public static FlagDefinition<IReadOnlyList<string>> Repeatable(string name, string valueName)
        {
            return Repeatable(name, valueName, ArgumentTypes.Text);
        }

        /// <summary>
        /// A flag that may be given any number of times, each value converted by <paramref name="type"/>; empty when it was not
        /// given.
        /// </summary>
        /// <typeparam name="T">What each value is read as.</typeparam>
        /// <param name="name">The flag with its dashes, e.g. <c>--tag</c>.</param>
        /// <param name="valueName">What one value is, shown in usage, e.g. <c>tagId</c>.</param>
        /// <param name="type">How each value is converted.</param>
        /// <returns>The flag.</returns>
        public static FlagDefinition<IReadOnlyList<T>> Repeatable<T>(string name, string valueName, ArgumentType<T> type)
        {
            return new FlagDefinition<IReadOnlyList<T>>(
                name, valueName, ArgumentKind.Repeatable, isRequired: false, given => given.All(type));
        }

        /// <summary>
        /// A flag that is present or absent, with no value.
        /// </summary>
        /// <param name="name">The flag with its dashes, e.g. <c>--archived</c>.</param>
        /// <returns>The flag.</returns>
        public static FlagDefinition<bool> Switch(string name)
        {
            return new FlagDefinition<bool>(name, valueName: "true", ArgumentKind.Switch, isRequired: false, given => given.IsGiven);
        }

        /// <summary>
        /// A required flag naming a file on the machine the command runs on, to read or to write. A command taking one cannot be
        /// offered as a tool.
        /// </summary>
        /// <param name="name">The flag with its dashes, e.g. <c>--output</c>.</param>
        /// <param name="valueName">What the value is, shown in usage, e.g. <c>path</c>.</param>
        /// <returns>The flag.</returns>
        public static FlagDefinition<LocalPath> RequiredLocalPath(string name, string valueName)
        {
            return new FlagDefinition<LocalPath>(name, valueName, ArgumentKind.LocalPath, isRequired: true, given => given.Path());
        }

        /// <summary>
        /// The command's request body, required: <c>--body &lt;file.json&gt;</c> on a command line, the property <c>body</c>
        /// holding the JSON itself in a tool call. Decoding it is the command's (see <see cref="RequestBody"/>).
        /// </summary>
        /// <returns>The flag.</returns>
        public static FlagDefinition<RequestBody> Body()
        {
            return new FlagDefinition<RequestBody>(
                BodyName, valueName: "file.json", ArgumentKind.Body, isRequired: true, given => given.Body());
        }
    }
}
