namespace EasyReasy.Commands
{
    /// <summary>
    /// An argument read as a <typeparamref name="T"/>. The type says what reading it gives: an optional flag's is nullable, a
    /// repeated argument's is a list, a switch's is a <see cref="bool"/>. Made by <see cref="Positional"/> and <see cref="Flag"/>.
    /// </summary>
    /// <remarks>
    /// Without members, since it is only what lets the compiler check <see cref="CommandArguments.Get{T}"/>'s type. The converted
    /// values are of different types, so they are kept as objects, and cast in that one place.
    /// </remarks>
    /// <typeparam name="T">What the argument is read as.</typeparam>
    public interface ICommandArgument<T>
    {
    }
}
