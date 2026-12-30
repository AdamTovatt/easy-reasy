namespace EasyReasy.Commands
{
    /// <summary>
    /// A flag read as a <typeparamref name="T"/>. Made by <see cref="Flag"/>.
    /// </summary>
    /// <typeparam name="T">What the flag is read as.</typeparam>
    public sealed class FlagDefinition<T> : FlagDefinition, ICommandArgument<T>
    {
        private readonly Func<GivenArgument, T> _read;

        internal FlagDefinition(string name, string valueName, ArgumentKind kind, bool isRequired, Func<GivenArgument, T> read)
            : base(name, valueName, kind, isRequired)
        {
            _read = read;
        }

        T ICommandArgument<T>.Read(GivenArgument given)
        {
            return _read(given);
        }
    }
}
