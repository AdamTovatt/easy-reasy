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
        /// Awaits a call whose answer carries nothing to read. Where the specification declares a body without a type, the
        /// generated client hands back a stream, which is released here.
        /// </summary>
        /// <param name="call">The generated call.</param>
        /// <returns>A task that completes when the API has answered.</returns>
        public static async Task DiscardAsync(Task<Stream?> call)
        {
            Stream? body = await call;

            if (body != null)
            {
                await body.DisposeAsync();
            }
        }
    }
}
