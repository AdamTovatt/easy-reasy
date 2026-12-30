namespace EasyReasy.Commands
{
    /// <summary>
    /// A positional argument read as a <typeparamref name="T"/>. Made by <see cref="Positional"/>.
    /// </summary>
    /// <typeparam name="T">What the argument is read as.</typeparam>
    public sealed class PositionalDefinition<T> : PositionalDefinition, ICommandArgument<T>
    {
        private readonly Func<GivenArgument, T> _read;

        internal PositionalDefinition(string name, ArgumentKind kind, Func<GivenArgument, T> read)
            : base(name, kind)
        {
            _read = read;
        }

        T ICommandArgument<T>.Read(GivenArgument given)
        {
            return _read(given);
        }
    }
}
