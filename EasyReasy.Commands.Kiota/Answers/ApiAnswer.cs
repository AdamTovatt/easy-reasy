namespace EasyReasy.Commands.Kiota
{
    /// <summary>
    /// Takes what a generated call returns as what the API is known to answer: always content, or nothing to read.
    /// </summary>
    public static class ApiAnswer
    {
        /// <summary>
        /// Returns what a generated call answered, for a call the API always answers with content. A generated call's result is
        /// nullable, since a specification cannot promise a body; one missing is the API misbehaving, and refused as that.
        /// </summary>
        /// <typeparam name="T">The answer's type.</typeparam>
        /// <param name="answer">What the call returned, or a part of it the API always fills in.</param>
        /// <returns>The answer.</returns>
        /// <exception cref="CommandException">If there is none. Not shown to a remote caller, who can do nothing about it.</exception>
        public static T Required<T>(T? answer)
            where T : class
        {
            return answer ?? throw new CommandException("The server answered without the content the API promises.")
            {
                IsForRemoteCaller = false,
            };
        }

        /// <summary>
        /// Awaits a call and ignores its answer. Where the specification declares a body without a type, a generated call returns
        /// a <c>Task&lt;Stream?&gt;</c>, whose stream is disposed of here.
        /// </summary>
        /// <param name="call">What the generated call returned. A stream typed as anything but <see cref="Stream"/> is not disposed of.</param>
        /// <returns>A task that completes when the API has answered.</returns>
        public static async Task DiscardAsync(Task call)
        {
            await call;

            // The parameter is a plain Task so that calls without an answer fit too, so whether there is a stream is found here.
            if (call is Task<Stream?> streaming && await streaming is Stream body)
            {
                await body.DisposeAsync();
            }
        }
    }
}
