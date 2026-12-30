namespace EasyReasy.Commands
{
    /// <summary>
    /// What a call gave, by declared argument and still as text: what each front end makes of its own syntax, and all the
    /// binder sees of a call.
    /// </summary>
    internal sealed class CommandInput
    {
        private readonly Dictionary<CommandArgument, List<string>> _values = new Dictionary<CommandArgument, List<string>>();

        /// <summary>
        /// Where the body is read from, once the arguments are converted; null when none was given. One place rather than one for
        /// each argument, since a body is always <c>--body</c> and a command therefore takes at most one.
        /// </summary>
        public IRequestBodySource? Body { get; private set; }

        /// <summary>
        /// Whether more positionals were given than the command takes.
        /// </summary>
        public bool HasExcessPositional { get; set; }

        public void AddValue(CommandArgument argument, string value)
        {
            Mark(argument).Add(value);
        }

        public void SetSwitch(CommandArgument argument)
        {
            Mark(argument);
        }

        public void SetBody(CommandArgument argument, IRequestBodySource body)
        {
            Mark(argument);
            Body = body;
        }

        public bool IsGiven(CommandArgument argument)
        {
            return _values.ContainsKey(argument);
        }

        public IReadOnlyList<string> ValuesOf(CommandArgument argument)
        {
            return _values.TryGetValue(argument, out List<string>? values) ? values : Array.Empty<string>();
        }

        private List<string> Mark(CommandArgument argument)
        {
            if (!_values.TryGetValue(argument, out List<string>? values))
            {
                values = new List<string>();
                _values[argument] = values;
            }

            return values;
        }
    }
}
