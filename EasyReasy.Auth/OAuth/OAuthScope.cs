namespace EasyReasy.Auth
{
    /// <summary>
    /// The rule for a scope token the server writes itself, into its metadata or a challenge.
    /// </summary>
    internal static class OAuthScope
    {
        /// <summary>
        /// What a valid token is, for an error message.
        /// </summary>
        public const string TokenRule = "non-empty scope tokens of printable ASCII without spaces, quotes or backslashes (RFC 6749 section 3.3)";

        /// <summary>
        /// Whether a value is a scope token (RFC 6749 section 3.3) that can be written inside a quoted
        /// <c>WWW-Authenticate</c> parameter unescaped: printable ASCII, without a space, quote or backslash.
        /// </summary>
        /// <param name="scope">The value.</param>
        /// <returns>Whether it is such a token.</returns>
        public static bool IsValidToken(string? scope)
        {
            return !string.IsNullOrEmpty(scope) && scope.All(character => character > ' ' && character != '"' && character != '\\' && character <= '~');
        }
    }
}
