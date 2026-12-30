namespace EasyReasy.Commands
{
    /// <summary>
    /// What a call gave for one declared argument, as the argument's own conversion sees it.
    /// </summary>
    internal sealed class GivenArgument
    {
        private readonly CommandDefinition _command;
        private readonly CommandArgument _argument;
        private readonly CommandInput _input;
        private readonly ICommandNaming _naming;

        public GivenArgument(CommandDefinition command, CommandArgument argument, CommandInput input, ICommandNaming naming)
        {
            _command = command;
            _argument = argument;
            _input = input;
            _naming = naming;
        }

        public bool IsGiven => _input.IsGiven(_argument);

        /// <summary>
        /// The one value, which the binder has seen is there.
        /// </summary>
        public T One<T>(ArgumentType<T> type)
        {
            return Convert(_input.ValuesOf(_argument)[0], type);
        }

        public IReadOnlyList<T> All<T>(ArgumentType<T> type)
        {
            return _input.ValuesOf(_argument).Select(text => Convert(text, type)).ToList();
        }

        public LocalPath Path()
        {
            return new LocalPath(_input.ValuesOf(_argument)[0]);
        }

        public RequestBody Body()
        {
            return (_input.Body ?? throw new InvalidOperationException($"{_argument.Name} was read before it was given.")).Read();
        }

        private T Convert<T>(string text, ArgumentType<T> type)
        {
            return type.TryConvert(text, out T? value)
                ? value
                : throw ArgumentRefusal.For(_command, _naming, $"{_naming.Argument(_argument)} takes {type.Expected}, not '{text}'.");
        }
    }
}
