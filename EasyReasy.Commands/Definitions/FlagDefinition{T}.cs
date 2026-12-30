namespace EasyReasy.Commands
{
    /// <summary>
    /// A flag read as a <typeparamref name="T"/>. Made by <see cref="Flag"/>.
    /// </summary>
    /// <typeparam name="T">What the flag is read as.</typeparam>
    public sealed class FlagDefinition<T> : FlagDefinition, ICommandArgument<T>
    {
        private readonly Func<GivenArgument, T> _convert;

        internal FlagDefinition(string name, string valueName, ArgumentKind kind, bool isRequired, Func<GivenArgument, T> convert)
            : base(name, valueName, kind, isRequired)
        {
            _convert = convert;
        }

        internal override object? Convert(GivenArgument given)
        {
            return _convert(given);
        }
    }
}
