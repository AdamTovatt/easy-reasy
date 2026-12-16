using System.Text.Json;
using System.Text.Json.Serialization;

namespace EasyReasy.Auth
{
    /// <summary>
    /// The body a browser receives from a sign-in or refresh that keeps the refresh token in the
    /// <c>__Secure-refresh_token</c> cookie: the access token and its expiry, and never the refresh token.
    /// </summary>
    /// <remarks>
    /// Only the library makes one, through the refresh-token cookie endpoints and the
    /// <see cref="HttpContextExtensions"/> helpers that write the cookie, so an endpoint in cookie mode never
    /// handles the refresh token's string. Keep the access token in memory, not in <c>localStorage</c>. It has no
    /// <c>FromJson</c>, unlike the package's other bodies, on purpose: browser script reads it, and
    /// <c>EasyReasy.Auth.Client</c> uses the body routes, which answer with <see cref="AuthResponse"/>.
    /// </remarks>
    public sealed class BrowserSessionResponse
    {
        /// <summary>
        /// The JWT access token.
        /// </summary>
        [JsonPropertyName("token")]
        public string Token { get; }

        /// <summary>
        /// The expiration date/time of the access token in ISO 8601 format (UTC).
        /// </summary>
        [JsonPropertyName("expiresAt")]
        public string ExpiresAt { get; }

        internal BrowserSessionResponse(AuthResponse authResponse)
        {
            Token = authResponse.Token;
            ExpiresAt = authResponse.ExpiresAt;
        }

        /// <summary>
        /// Serializes this <see cref="BrowserSessionResponse"/> instance to a JSON string.
        /// </summary>
        /// <returns>A JSON string representation of this <see cref="BrowserSessionResponse"/> instance.</returns>
        public string ToJson()
        {
            return JsonSerializer.Serialize(this);
        }

        /// <summary>
        /// Returns a string representation of this <see cref="BrowserSessionResponse"/> instance with the token
        /// redacted, to prevent accidental secret leakage in logs.
        /// </summary>
        /// <returns>A string representation with the token replaced by "[REDACTED]".</returns>
        public override string ToString()
        {
            return $"{{\"token\":\"[REDACTED]\",\"expiresAt\":{JsonSerializer.Serialize(ExpiresAt)}}}";
        }
    }
}
