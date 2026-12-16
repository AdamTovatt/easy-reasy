using Microsoft.AspNetCore.Http;
using System.Diagnostics.CodeAnalysis;

namespace EasyReasy.Auth
{
    /// <summary>
    /// The outcome of a refresh from the <c>__Secure-refresh_token</c> cookie, from
    /// <see cref="RefreshTokenCookieHttpContextExtensions.RefreshWithRefreshTokenCookieAsync"/>.
    /// </summary>
    /// <remarks>
    /// Answer with <see cref="ToHttpResult"/>, so an endpoint of your own answers each outcome as the built-in
    /// <c>POST {Path}/refresh</c> does, and only a refused token counts toward the brute-force delay.
    /// </remarks>
    public sealed class BrowserSessionRefreshResult
    {
        private BrowserSessionRefreshResult(BrowserSessionRefreshStatus status, BrowserSessionResponse? session)
        {
            Status = status;
            Session = session;
        }

        /// <summary>
        /// How the refresh ended.
        /// </summary>
        public BrowserSessionRefreshStatus Status { get; }

        /// <summary>
        /// The body to answer with when the refresh succeeded, otherwise <c>null</c>.
        /// </summary>
        public BrowserSessionResponse? Session { get; }

        /// <summary>
        /// Whether the refresh succeeded, so <see cref="Session"/> is set.
        /// </summary>
        [MemberNotNullWhen(true, nameof(Session))]
        public bool Success => Status == BrowserSessionRefreshStatus.Refreshed;

        /// <summary>
        /// The response for this outcome: <c>200 OK</c> with <see cref="Session"/>, or the status each
        /// <see cref="BrowserSessionRefreshStatus"/> value names.
        /// </summary>
        /// <returns>The result to return from the endpoint.</returns>
        public IResult ToHttpResult()
        {
            return Status switch
            {
                BrowserSessionRefreshStatus.Refreshed => Results.Ok(Session),
                BrowserSessionRefreshStatus.RequestRefused => Results.StatusCode(StatusCodes.Status403Forbidden),
                BrowserSessionRefreshStatus.NoSession => Results.BadRequest(),
                _ => Results.Unauthorized(),
            };
        }

        internal static BrowserSessionRefreshResult Refreshed(BrowserSessionResponse session)
        {
            return new BrowserSessionRefreshResult(BrowserSessionRefreshStatus.Refreshed, session);
        }

        internal static BrowserSessionRefreshResult Refused(BrowserSessionRefreshStatus status)
        {
            return new BrowserSessionRefreshResult(status, session: null);
        }
    }
}
