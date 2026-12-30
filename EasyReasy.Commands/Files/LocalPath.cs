namespace EasyReasy.Commands
{
    /// <summary>
    /// A path on the machine the command runs on. Only an argument declared as one gives it (<see cref="Positional.LocalPath"/>,
    /// <see cref="Flag.RequiredLocalPath"/>), and a command taking such an argument cannot be offered as a tool, where the
    /// machine would be the server. Reach files only through one, so that a command that touches a file says so.
    /// </summary>
    public sealed class LocalPath
    {
        internal LocalPath(string value)
        {
            Value = value.Length > 0 ? value : throw new CommandException("An empty path names no file.");
        }

        /// <summary>
        /// The path as given.
        /// </summary>
        public string Value { get; }

        /// <summary>
        /// The path in full, from the working directory.
        /// </summary>
        public string FullPath => Path.GetFullPath(Value);

        /// <inheritdoc />
        public override string ToString()
        {
            return Value;
        }
    }
}
