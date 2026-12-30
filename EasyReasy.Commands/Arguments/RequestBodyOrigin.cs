namespace EasyReasy.Commands
{
    /// <summary>
    /// Where a request body came from, as a refusal of it reads.
    /// </summary>
    public sealed record RequestBodyOrigin
    {
        private RequestBodyOrigin(string subject, string possessive)
        {
            Subject = subject;
            Possessive = possessive;
        }

        /// <summary>
        /// A body given in the call itself.
        /// </summary>
        public static RequestBodyOrigin Inline { get; } = new RequestBodyOrigin("The body", "The body's");

        /// <summary>
        /// The body as the subject of a sentence: <c>The body</c>, or the file's path.
        /// </summary>
        public string Subject { get; }

        /// <summary>
        /// The body as the owner of one of its fields: <c>The body's</c> or <c>The body file's</c>.
        /// </summary>
        public string Possessive { get; }

        /// <summary>
        /// A body read from a file.
        /// </summary>
        /// <param name="path">The file's path as given.</param>
        /// <returns>The origin.</returns>
        public static RequestBodyOrigin File(string path)
        {
            return new RequestBodyOrigin(path, "The body file's");
        }
    }
}
