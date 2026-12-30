namespace EasyReasy.Commands
{
    /// <summary>
    /// What a tool call answers. <see cref="Text"/> is always fit for a remote caller: an error that was not written for one is
    /// answered with <see cref="FailedOnTheHost"/>, and is the host's to log.
    /// </summary>
    public sealed class ToolCallOutcome
    {
        /// <summary>
        /// The answer to a call that failed for a reason not written for its caller.
        /// </summary>
        public const string FailedOnTheHost = "Error: the server failed to run this call; the cause is in its log.";

        private ToolCallOutcome(string text, CommandFile? file, bool isError, Exception? hostFailure)
        {
            Text = text;
            File = file;
            IsError = isError;
            HostFailure = hostFailure;
        }

        /// <summary>
        /// The command's JSON, or the error line for the caller.
        /// </summary>
        public string Text { get; }

        /// <summary>
        /// The file the command answered with beside its JSON, if any; never on a failure.
        /// </summary>
        public CommandFile? File { get; }

        /// <summary>
        /// Whether the call failed, and <see cref="Text"/> is an error line.
        /// </summary>
        public bool IsError { get; }

        /// <summary>
        /// What ended the call when its caller is not told, for the host to log: this is the only place it is seen. Null for a
        /// call that succeeded, and for one whose error line is the whole story.
        /// </summary>
        public Exception? HostFailure { get; }

        internal static ToolCallOutcome Succeeded(CommandResult result)
        {
            return new ToolCallOutcome(result.Json, result.File, isError: false, hostFailure: null);
        }

        internal static ToolCallOutcome Failed(Exception failure)
        {
            return failure is CommandException { IsForRemoteCaller: true }
                ? new ToolCallOutcome(ErrorLine.For(failure), file: null, isError: true, hostFailure: null)
                : new ToolCallOutcome(FailedOnTheHost, file: null, isError: true, hostFailure: failure);
        }
    }
}
