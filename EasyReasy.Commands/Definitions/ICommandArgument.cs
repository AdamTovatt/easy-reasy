namespace EasyReasy.Commands
{
    /// <summary>
    /// An argument read as a <typeparamref name="T"/>. The type says what reading it gives: an optional flag's is nullable, a
    /// repeated argument's is a list, a switch's is a <see cref="bool"/>.
    /// </summary>
    /// <typeparam name="T">What the argument is read as.</typeparam>
    public interface ICommandArgument<T>
    {
        /// <summary>
        /// Reads the argument from what was given for it. Internal, so only the arguments this package makes are arguments.
        /// </summary>
        internal T Read(GivenArgument given);
    }
}
