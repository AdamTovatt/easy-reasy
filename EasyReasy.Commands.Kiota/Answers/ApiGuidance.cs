namespace EasyReasy.Commands.Kiota
{
    /// <summary>
    /// What an error tells its reader when the trouble is not the request but what it stands on: the credential, the account, or
    /// the address. Only the application knows what those are and how they are put right.
    /// </summary>
    public sealed class ApiGuidance
    {
        /// <summary>
        /// What the requests authenticate with, as a refusal names it, e.g. <c>the saved session</c>.
        /// </summary>
        public required string Credential { get; init; }

        /// <summary>
        /// What to do when the API refuses <see cref="Credential"/> (401), as a sentence.
        /// </summary>
        public required string WhenRefused { get; init; }

        /// <summary>
        /// Why the API does not let the account make a call (403), as the end of a sentence, e.g.
        /// <c>your account's role does not allow it.</c>
        /// </summary>
        public required string WhenForbidden { get; init; }

        /// <summary>
        /// What to check when something other than the API answers, as a sentence.
        /// </summary>
        public required string WhenNotTheApi { get; init; }
    }
}
