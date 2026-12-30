namespace EasyReasy.Commands
{
    /// <summary>
    /// A positional argument read as a <typeparamref name="T"/>. Made by <see cref="Positional"/>.
    /// </summary>
    /// <typeparam name="T">What the argument is read as.</typeparam>
    public sealed class PositionalDefinition<T> : PositionalDefinition, ICommandArgument<T>
    {
        private readonly Func<GivenArgument, T> _convert;

        internal PositionalDefinition(string name, ArgumentKind kind, Func<GivenArgument, T> convert)
            : base(name, kind)
        {
            _convert = convert;
        }

        internal override object? Convert(GivenArgument given)
        {
            return _convert(given);
        }
    }
}
