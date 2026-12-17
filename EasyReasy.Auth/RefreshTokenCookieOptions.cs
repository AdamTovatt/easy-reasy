namespace EasyReasy.Auth
{
    /// <summary>
    /// Turns on the refresh-token cookie for browser sessions: where the <c>__Secure-refresh_token</c> cookie is sent
    /// and which pages may ask for it to be used. Set it on <see cref="EasyReasyAuthOptions.RefreshTokenCookie"/>.
    /// </summary>
    /// <remarks>
    /// The cookie is <c>HttpOnly</c>, <c>Secure</c>, <c>SameSite=Strict</c> and host-only, with <c>Path</c> set to
    /// <c>PathBase</c> plus <see cref="Path"/>, so no script can read it and the browser sends it only to that path.
    /// It is read or written only on a <c>POST</c> whose <c>Origin</c> header is one of <see cref="AllowedOrigins"/>.
    /// </remarks>
    public sealed class RefreshTokenCookieOptions
    {
        /// <summary>
        /// The path prefix the cookie is scoped to, such as <c>/api/auth/session</c>.
        /// <see cref="AuthApplicationBuilderExtensions.AddRefreshTokenCookieEndpoints"/> maps its sign-in, refresh and
        /// sign-out under it, and an endpoint of your own that refreshes or signs out through the cookie must sit
        /// under it too, since the browser sends the cookie nowhere else. It must start with <c>/</c>, must not end
        /// with one, and must not hold, equal or lie inside another route the library maps.
        /// </summary>
        public required string Path { get; init; }

        /// <summary>
        /// The origins whose pages may sign in with the cookie, refresh from it and sign out, each written as a browser
        /// sends it in the <c>Origin</c> header: scheme, host and a port only when it is not the scheme's default, such
        /// as <c>https://app.example.com</c> or <c>http://localhost:5173</c>. A cookie sign-in or refresh from any other
        /// page is answered 403, and a sign-out from one changes nothing. At least one is required. They are never
        /// derived from the request's <c>Host</c> or forwarded headers.
        /// </summary>
        public required IReadOnlyList<string> AllowedOrigins { get; init; }
    }
}
