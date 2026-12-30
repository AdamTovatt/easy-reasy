namespace EasyReasy.Commands
{
    /// <summary>
    /// How an argument is given, which decides how each front end reads it, its usage and its schema. Internal: an application
    /// picks a factory (<see cref="Positional"/>, <see cref="Flag"/>), so a new kind is a new factory and breaks nobody.
    /// </summary>
    internal enum ArgumentKind
    {
        /// <summary>
        /// One value.
        /// </summary>
        Value,

        /// <summary>
        /// Any number of values.
        /// </summary>
        Repeatable,

        /// <summary>
        /// Present or absent, with no value.
        /// </summary>
        Switch,

        /// <summary>
        /// A path on the machine the command runs on (see <see cref="Commands.LocalPath"/>).
        /// </summary>
        LocalPath,

        /// <summary>
        /// A request body: a JSON file's name on a command line, the JSON itself in a tool call.
        /// </summary>
        Body,
    }
}
