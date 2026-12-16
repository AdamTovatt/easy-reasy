namespace EasyReasy.Auth
{
    /// <summary>
    /// The <c>WWW-Authenticate</c> challenges a protected resource answers a client with, both naming the protected
    /// resource metadata (RFC 9728 section 5.1), which is how an MCP client finds the authorization server: the 401 the
    /// JWT bearers answer, and the 403 for a token that lacks a scope (RFC 6750 section 3.1).
    /// </summary>
    internal static class OAuthBearerChallenge
    {
        /// <summary>
        /// The JWT bearers' 401 challenge: the metadata, and the server's <see cref="OAuthServerSettings.ScopesSupported"/>
        /// when it names any. The bearer adds its <c>error</c> after it when a token was rejected.
        /// </summary>
        /// <param name="settings">The server's settings.</param>
        /// <returns>The challenge, to set as <c>JwtBearerOptions.Challenge</c>.</returns>
        public static string Unauthorized(OAuthServerSettings settings)
        {
            string challenge = $"Bearer {ResourceMetadata(settings)}";
            if (settings.ScopesSupported.Count > 0)
            {
                challenge += $", {Scope(settings.ScopesSupported)}";
            }

            return challenge;
        }

        /// <summary>
        /// The 403 challenge for a token that lacks a scope, laid out as the MCP authorization spec's example:
        /// <c>Bearer error="insufficient_scope", scope="...", resource_metadata="..."</c>.
        /// </summary>
        /// <param name="settings">The server's settings.</param>
        /// <param name="requiredScopes">Every scope the operation needs, each a valid token (<see cref="OAuthScope.IsValidToken"/>).</param>
        /// <returns>The <c>WWW-Authenticate</c> value.</returns>
        public static string InsufficientScope(OAuthServerSettings settings, IReadOnlyList<string> requiredScopes)
        {
            return $"Bearer error=\"{OAuthError.InsufficientScope}\", {Scope(requiredScopes)}, {ResourceMetadata(settings)}";
        }

        private static string ResourceMetadata(OAuthServerSettings settings)
        {
            return $"resource_metadata=\"{settings.ProtectedResourceMetadataUrl}\"";
        }

        // Scope tokens carry no quote or backslash (OAuthScope.IsValidToken, checked where they come in), so they are
        // written inside the quotes as they are.
        private static string Scope(IReadOnlyList<string> scopes)
        {
            return $"scope=\"{string.Join(' ', scopes)}\"";
        }
    }
}
