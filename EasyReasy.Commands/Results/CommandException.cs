namespace EasyReasy.Commands
{
    /// <summary>
    /// A failure a command diagnosed and described for whoever runs it: wrong arguments, a refusal with its reason. Its message is
    /// shown as it stands; anything else that ends a command is reported as unexpected, and a remote caller is not shown it.
    /// </summary>
    public class CommandException : Exception
    {
        /// <summary>
        /// Initializes a failure described by <paramref name="message"/>.
        /// </summary>
        /// <param name="message">What went wrong and, where there is one, what to do about it.</param>
        public CommandException(string message)
            : base(message)
        {
        }

        /// <summary>
        /// Initializes a failure that describes <paramref name="innerException"/>.
        /// </summary>
        /// <param name="message">What went wrong and, where there is one, what to do about it.</param>
        /// <param name="innerException">The failure this describes.</param>
        public CommandException(string message, Exception innerException)
            : base(message, innerException)
        {
        }

        /// <summary>
        /// Whether a remote caller may read the message, true unless set. Set it to false for a failure that is the host's to
        /// look into, such as the server's own credential refused: a CLI still prints it, while a tool call answers a generic
        /// line and leaves the message to the host's log.
        /// </summary>
        public bool IsForRemoteCaller { get; init; } = true;
    }
}
