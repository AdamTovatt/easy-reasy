namespace EasyReasy.Auth
{
    /// <summary>
    /// How a refresh from the <c>__Secure-refresh_token</c> cookie ended, as
    /// <see cref="BrowserSessionRefreshResult.Status"/> reports it.
    /// </summary>
    public enum BrowserSessionRefreshStatus
    {
        /// <summary>
        /// The token was rotated and the cookies rewritten; <see cref="BrowserSessionRefreshResult.Session"/> holds the
        /// body. Answered with <c>200 OK</c>.
        /// </summary>
        Refreshed,

        /// <summary>
        /// The request was not a <c>POST</c> from an allowed origin, so the cookie was not read and nothing changed.
        /// Answered with <c>403 Forbidden</c>, which the brute-force delay does not count: no credential was tried.
        /// </summary>
        RequestRefused,

        /// <summary>
        /// The request carried no cookie, as from a browser that is signed out, so the cookies were expired. Answered
        /// with <c>400 Bad Request</c>, which the brute-force delay does not count, as for any request without a
        /// credential.
        /// </summary>
        NoSession,

        /// <summary>
        /// <see cref="IRefreshTokenService.RefreshAsync"/> refused the cookie's token, so the cookies were expired.
        /// Answered with <c>401 Unauthorized</c>, which the brute-force delay counts, through
        /// <see cref="RefreshResult.ToRefusalHttpResult"/>.
        /// </summary>
        RefreshRefused,
    }
}
