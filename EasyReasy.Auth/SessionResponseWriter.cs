using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace EasyReasy.Auth
{
    /// <summary>
    /// The one place a session reaches the browser or client: every built-in sign-in and refresh, every provider
    /// sign-in through <see cref="ExternalSignInEndpoint.HandleAsync"/>, and the <see cref="HttpContextExtensions"/>
    /// session helpers end here, so the cookies they set and the body they answer with cannot drift apart.
    /// </summary>
    internal static class SessionResponseWriter
    {
        /// <summary>
        /// Ends a successful sign-in or refresh: in the transport the endpoint was mapped with, writes the cookies the
        /// options call for, marks the request as having authenticated the caller, and answers 200 with the body.
        /// </summary>
        /// <param name="context">The request that issued the session.</param>
        /// <param name="authResponse">The session issued.</param>
        /// <param name="refreshTokenExpiresAt">When its refresh token expires, when the issuer said; otherwise the
        /// cookie transport reads it from the store.</param>
        internal static async Task<IResult> CompleteAsync(HttpContext context, AuthResponse authResponse, DateTime? refreshTokenExpiresAt)
        {
            if (RefreshTokenCookieEndpointMetadata.IsOn(context))
            {
                RefreshTokenCookie cookie = RefreshTokenCookie.GetEnabled(
                    context,
                    $"An endpoint marked with {nameof(RefreshTokenCookieEndpointConventionBuilderExtensions.WithRefreshTokenCookie)}");
                BrowserSessionResponse body = await WriteCookieSessionAsync(context, cookie, authResponse, refreshTokenExpiresAt);
                context.MarkAuthenticationSucceeded();
                return Results.Ok(body);
            }

            // The session is already issued, so a token too large for the access-token cookie is logged and the
            // sign-in still succeeds.
            SetAccessTokenCookieIfEnabled(context, authResponse);
            context.MarkAuthenticationSucceeded();
            return Results.Ok(authResponse);
        }

        /// <summary>
        /// Writes the refresh-token cookie, and the access-token cookie when that option is on, and returns the body
        /// without the refresh token. A session issued without a refresh token expires any refresh-token cookie the
        /// browser still holds, so a later refresh cannot bring back an earlier session.
        /// </summary>
        /// <exception cref="InvalidOperationException">
        /// Thrown when the cookie may not serve the request (not a <c>POST</c> from an allowed origin), by the cookie's
        /// write or clear and so before the access-token cookie is set; when the expiry must be read from the store and
        /// no <see cref="IRefreshTokenStore"/> is registered; or when the store does not know the token.
        /// </exception>
        internal static async Task<BrowserSessionResponse> WriteCookieSessionAsync(
            HttpContext context,
            RefreshTokenCookie cookie,
            AuthResponse authResponse,
            DateTime? refreshTokenExpiresAt)
        {
            if (authResponse.RefreshToken is null)
            {
                cookie.Clear(context);
            }
            else
            {
                DateTime expiresAt = refreshTokenExpiresAt ?? await ReadStoredExpiryAsync(context, authResponse.RefreshToken);
                TimeProvider timeProvider = context.RequestServices.GetRequiredService<TimeProvider>();
                cookie.Write(context, authResponse.RefreshToken, new DateTimeOffset(DateTime.SpecifyKind(expiresAt, DateTimeKind.Utc)), timeProvider);
            }

            SetAccessTokenCookieIfEnabled(context, authResponse);
            return new BrowserSessionResponse(authResponse);
        }

        /// <summary>
        /// Rotates the refresh token the cookie carries. On success writes the new cookies; on a refused rotation, or
        /// a request without the cookie, expires the cookies. A request the cookie's read refuses (not a <c>POST</c>
        /// from an allowed origin) changes nothing, so another page cannot end the session.
        /// </summary>
        /// <exception cref="InvalidOperationException">Thrown when the request lies outside the cookie's path.</exception>
        internal static async Task<BrowserSessionRefreshResult> RefreshFromCookieAsync(HttpContext context, RefreshTokenCookie cookie, IJwtTokenService jwtTokenService)
        {
            if (!cookie.TryReadToken(context.Request, out string? refreshToken))
            {
                return BrowserSessionRefreshResult.Refused(BrowserSessionRefreshStatus.RequestRefused);
            }

            if (refreshToken is null)
            {
                ClearSessionCookies(context, cookie);
                return BrowserSessionRefreshResult.Refused(BrowserSessionRefreshStatus.NoSession);
            }

            IRefreshTokenService refreshTokenService = context.RequestServices.GetRequiredService<IRefreshTokenService>();
            RefreshResult result = await refreshTokenService.RefreshAsync(refreshToken, jwtTokenService, context, context.RequestAborted);

            if (!result.Success)
            {
                ClearSessionCookies(context, cookie);
                return BrowserSessionRefreshResult.Refused(BrowserSessionRefreshStatus.RefreshRefused);
            }

            BrowserSessionResponse body = await WriteCookieSessionAsync(context, cookie, result.AuthResponse, result.RefreshTokenExpiresAt);
            context.MarkAuthenticationSucceeded();
            return BrowserSessionRefreshResult.Refreshed(body);
        }

        /// <summary>
        /// Revokes the family of the refresh token the cookie carries and expires the cookies. A request the cookie's
        /// read refuses changes nothing, so another page cannot sign the user out.
        /// </summary>
        /// <exception cref="InvalidOperationException">Thrown when the request lies outside the cookie's path.</exception>
        internal static async Task LogoutFromCookieAsync(HttpContext context, RefreshTokenCookie cookie)
        {
            if (!cookie.TryReadToken(context.Request, out string? refreshToken))
            {
                return;
            }

            IRefreshTokenService refreshTokenService = context.RequestServices.GetRequiredService<IRefreshTokenService>();
            await refreshTokenService.LogoutAsync(refreshToken, context, context.RequestAborted);
            ClearSessionCookies(context, cookie);
        }

        private static void ClearSessionCookies(HttpContext context, RefreshTokenCookie cookie)
        {
            cookie.Clear(context);

            if (context.IsAccessTokenCookieEnabled())
            {
                context.ClearAccessTokenCookie();
            }
        }

        private static void SetAccessTokenCookieIfEnabled(HttpContext context, AuthResponse authResponse)
        {
            if (context.IsAccessTokenCookieEnabled())
            {
                context.TrySetAccessTokenCookie(authResponse.Token);
            }
        }

        /// <summary>
        /// Reads the refresh token's expiry from the store, for an issuer that handed over only an
        /// <see cref="AuthResponse"/> (the built-in login and every provider sign-in).
        /// </summary>
        /// <remarks>
        /// Read here rather than carried on <see cref="AuthResponse"/>, whose public constructor and JSON every issuer
        /// and client share: the cookie is an additive feature of a minor release, so it does not change that type.
        /// The store is the one source of the expiry for every issuer, including an application's handler that builds
        /// its own <see cref="AuthResponse"/> rather than passing on the one the service returned, which a property
        /// carried on the response would refuse.
        /// </remarks>
        private static async Task<DateTime> ReadStoredExpiryAsync(HttpContext context, string refreshToken)
        {
            IRefreshTokenStore store = context.RequestServices.GetService<IRefreshTokenStore>()
                ?? throw new InvalidOperationException(
                    $"The refresh-token cookie reads the refresh token's expiry from {nameof(IRefreshTokenStore)}, which is not registered. " +
                    RefreshTokenCookie.RegisterRefreshTokenServiceAdvice);

            StoredRefreshToken? stored = await store.GetByTokenHashAsync(SecureToken.Hash(refreshToken), context.RequestAborted);

            return stored?.ExpiresAt
                ?? throw new InvalidOperationException(
                    "The session's refresh token is not in the refresh token store, so the refresh-token cookie's lifetime cannot be set. " +
                    $"Issue the session through {nameof(IRefreshTokenService)}.{nameof(IRefreshTokenService.StartSessionAsync)}.");
        }
    }
}
