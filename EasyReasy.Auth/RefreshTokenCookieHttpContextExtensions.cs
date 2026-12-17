using Microsoft.AspNetCore.Http;

namespace EasyReasy.Auth
{
    /// <summary>
    /// Extension methods for an endpoint of your own that keeps a browser session's refresh token in the
    /// <c>__Secure-refresh_token</c> cookie, as the endpoints of
    /// <see cref="AuthApplicationBuilderExtensions.AddRefreshTokenCookieEndpoints"/> do.
    /// </summary>
    public static class RefreshTokenCookieHttpContextExtensions
    {
        /// <summary>
        /// Whether the refresh-token cookie is on: <see cref="EasyReasyAuthOptions.RefreshTokenCookie"/> is set. The
        /// refresh-token cookie helpers throw when it is off.
        /// </summary>
        /// <param name="context">The HTTP context of the current request.</param>
        /// <returns><c>true</c> when <c>AddEasyReasyAuth</c> was called with <see cref="EasyReasyAuthOptions.RefreshTokenCookie"/> set.</returns>
        public static bool IsRefreshTokenCookieEnabled(this HttpContext context)
        {
            return RefreshTokenCookie.FindEnabled(context) != null;
        }

        /// <summary>
        /// Whether this request may receive the <c>__Secure-refresh_token</c> cookie: the option is on, and the request
        /// is a <c>POST</c> carrying exactly one <c>Origin</c> header, naming one of
        /// <see cref="RefreshTokenCookieOptions.AllowedOrigins"/>. The same rule decides when the cookie is read.
        /// </summary>
        /// <remarks>
        /// Check it in an endpoint of your own before starting or refreshing a session to keep in the cookie, and
        /// refuse the request (a <c>403</c>, as the built-in sign-ins answer) when it is <c>false</c>: a cookie set for
        /// a page outside the list could never be read back, so its session would end at the first refresh. Both
        /// <c>SetRefreshTokenCookieAsync</c> overloads throw on such a request.
        /// </remarks>
        /// <param name="context">The HTTP context of the current request.</param>
        /// <returns><c>true</c> when the cookie may be set on this request's response.</returns>
        public static bool CanSetRefreshTokenCookie(this HttpContext context)
        {
            return RefreshTokenCookie.FindEnabled(context)?.MayServe(context.Request) == true;
        }

        /// <summary>
        /// Keeps the refresh token of a session your own endpoint started in the <c>__Secure-refresh_token</c> cookie,
        /// and returns the body to answer the browser with, which carries the access token and no refresh token.
        /// </summary>
        /// <remarks>
        /// The cookie is <c>HttpOnly</c>, <c>Secure</c>, <c>SameSite=Strict</c> and host-only, with <c>Path</c> set to
        /// <c>PathBase</c> plus <see cref="RefreshTokenCookieOptions.Path"/> and <c>Max-Age</c> running to
        /// <see cref="SessionStartResult.RefreshTokenExpiresAt"/> (read from <see cref="IRefreshTokenStore"/> when the
        /// service left it unset). The access-token cookie is set too when <see cref="EasyReasyAuthOptions.CookieTokenPaths"/>
        /// is non-empty, and the request is marked with <see cref="HttpContextExtensions.MarkAuthenticationSucceeded"/>.
        /// Your endpoint need not sit under the cookie's path, but the request must be one
        /// <see cref="CanSetRefreshTokenCookie"/> accepts: check it before starting the session.
        /// </remarks>
        /// <param name="context">The HTTP context of the response to set the cookie on.</param>
        /// <param name="session">The session <see cref="IRefreshTokenService.StartSessionAsync"/> started.</param>
        /// <returns>The body to answer with.</returns>
        /// <exception cref="InvalidOperationException">
        /// Thrown when <see cref="EasyReasyAuthOptions.RefreshTokenCookie"/> is not set, when
        /// <see cref="CanSetRefreshTokenCookie"/> is <c>false</c> for the request (no cookie is written then, but the
        /// session already started stays in the store), or when the expiry must be read from a store that is not
        /// registered or does not know the token.
        /// </exception>
        public static async Task<BrowserSessionResponse> SetRefreshTokenCookieAsync(this HttpContext context, SessionStartResult session)
        {
            ArgumentNullException.ThrowIfNull(session);

            RefreshTokenCookie cookie = RefreshTokenCookie.GetEnabled(context, nameof(SetRefreshTokenCookieAsync));
            BrowserSessionResponse body = await SessionResponseWriter.WriteCookieSessionAsync(context, cookie, session.AuthResponse, session.RefreshTokenExpiresAt);
            context.MarkAuthenticationSucceeded();
            return body;
        }

        /// <summary>
        /// Keeps the new refresh token of a refresh your own endpoint made in the <c>__Secure-refresh_token</c> cookie,
        /// as <see cref="SetRefreshTokenCookieAsync(HttpContext, SessionStartResult)"/> does for a new session, and
        /// returns the body to answer the browser with.
        /// </summary>
        /// <remarks>
        /// To refresh from the cookie itself, call <see cref="RefreshWithRefreshTokenCookieAsync"/> instead, which also
        /// reads the cookie and handles a refused refresh. Check <see cref="CanSetRefreshTokenCookie"/> before
        /// refreshing: the refresh has already used up the old token, so a throw here loses the new one, and the
        /// browser's old token then counts as reused and ends the session.
        /// </remarks>
        /// <param name="context">The HTTP context of the response to set the cookie on.</param>
        /// <param name="result">A successful result of <see cref="IRefreshTokenService.RefreshAsync"/>.</param>
        /// <returns>The body to answer with.</returns>
        /// <exception cref="ArgumentException">Thrown when <paramref name="result"/> is a failure.</exception>
        /// <exception cref="InvalidOperationException">
        /// Thrown when <see cref="EasyReasyAuthOptions.RefreshTokenCookie"/> is not set, when
        /// <see cref="CanSetRefreshTokenCookie"/> is <c>false</c> for the request (no cookie is written then, and the
        /// refresh already made is not undone), or when the expiry must be read from a store that is not registered or
        /// does not know the token.
        /// </exception>
        public static async Task<BrowserSessionResponse> SetRefreshTokenCookieAsync(this HttpContext context, RefreshResult result)
        {
            ArgumentNullException.ThrowIfNull(result);

            if (!result.Success)
            {
                throw new ArgumentException("A failed refresh has no session to keep; answer it with a refusal and clear the cookie instead.", nameof(result));
            }

            RefreshTokenCookie cookie = RefreshTokenCookie.GetEnabled(context, nameof(SetRefreshTokenCookieAsync));
            BrowserSessionResponse body = await SessionResponseWriter.WriteCookieSessionAsync(context, cookie, result.AuthResponse, result.RefreshTokenExpiresAt);
            context.MarkAuthenticationSucceeded();
            return body;
        }

        /// <summary>
        /// Refreshes the session from the <c>__Secure-refresh_token</c> cookie: rotates its token through
        /// <see cref="IRefreshTokenService.RefreshAsync"/>, rewrites the cookie and returns the outcome, whose
        /// <see cref="BrowserSessionRefreshResult.ToHttpResult"/> is the response to answer with.
        /// </summary>
        /// <remarks>
        /// The cookie is honoured only on a <c>POST</c> whose <c>Origin</c> is one of
        /// <see cref="RefreshTokenCookieOptions.AllowedOrigins"/>. Any other request is
        /// <see cref="BrowserSessionRefreshStatus.RequestRefused"/> and leaves the cookies as they are, so another page
        /// cannot end the session. A request without the cookie (<see cref="BrowserSessionRefreshStatus.NoSession"/>),
        /// or a refresh the service refuses (<see cref="BrowserSessionRefreshStatus.RefreshRefused"/>), expires the
        /// cookie, and the access-token cookie when that option is on. On success the access-token cookie is replaced
        /// too, and the request is marked with <see cref="HttpContextExtensions.MarkAuthenticationSucceeded"/>. Only a
        /// request that reaches <see cref="IRefreshTokenService.RefreshAsync"/> fires the
        /// <see cref="IAuthAuditLogger.OnRefreshAsync"/> hook: a refused request or one without the cookie fires none.
        /// Tabs sharing the cookie must not refresh at the same time.
        /// </remarks>
        /// <param name="context">The HTTP context of the refresh request.</param>
        /// <param name="jwtTokenService">The JWT token service used to create the new access token.</param>
        /// <returns>The outcome.</returns>
        /// <exception cref="InvalidOperationException">
        /// Thrown when <see cref="EasyReasyAuthOptions.RefreshTokenCookie"/> is not set, or when the endpoint lies
        /// outside <see cref="RefreshTokenCookieOptions.Path"/>, where the browser never sends the cookie.
        /// </exception>
        public static Task<BrowserSessionRefreshResult> RefreshWithRefreshTokenCookieAsync(this HttpContext context, IJwtTokenService jwtTokenService)
        {
            ArgumentNullException.ThrowIfNull(jwtTokenService);

            RefreshTokenCookie cookie = RefreshTokenCookie.GetEnabled(context, nameof(RefreshWithRefreshTokenCookieAsync));
            return SessionResponseWriter.RefreshFromCookieAsync(context, cookie, jwtTokenService);
        }

        /// <summary>
        /// Logs the browser out: revokes the family of the refresh token in the <c>__Secure-refresh_token</c> cookie
        /// through <see cref="IRefreshTokenService.LogoutAsync"/> and expires the cookie, and the access-token cookie
        /// when that option is on.
        /// </summary>
        /// <remarks>
        /// As for <see cref="RefreshWithRefreshTokenCookieAsync"/>, only a <c>POST</c> from an allowed origin is
        /// honoured; any other request changes nothing, so another page cannot log the user out, and fires no
        /// <see cref="IAuthAuditLogger.OnLogoutAsync"/> hook. Answer 204 either way, so the response does not tell which
        /// it was.
        /// </remarks>
        /// <param name="context">The HTTP context of the logout request.</param>
        /// <returns>A task that completes when the family is revoked and the cookies are expired.</returns>
        /// <exception cref="InvalidOperationException">
        /// Thrown when <see cref="EasyReasyAuthOptions.RefreshTokenCookie"/> is not set, or when the endpoint lies
        /// outside <see cref="RefreshTokenCookieOptions.Path"/>, where the browser never sends the cookie.
        /// </exception>
        public static Task LogoutWithRefreshTokenCookieAsync(this HttpContext context)
        {
            RefreshTokenCookie cookie = RefreshTokenCookie.GetEnabled(context, nameof(LogoutWithRefreshTokenCookieAsync));
            return SessionResponseWriter.LogoutFromCookieAsync(context, cookie);
        }
    }
}
