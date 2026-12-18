using Microsoft.AspNetCore.Http;
using System.Diagnostics;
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
        private BrowserSessionRefreshResult(BrowserSessionRefreshStatus status, BrowserSessionResponse? session, RefreshRefusal? refusal)
        {
            Status = status;
            Session = session;
            Refusal = refusal;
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
        /// Why the <see cref="IRefreshClaimsResolver"/> denied the refresh, when it said so with
        /// <see cref="RefreshClaimsDecision.Deny(string)"/>; <c>null</c> for every other outcome.
        /// </summary>
        public RefreshRefusal? Refusal { get; }

        /// <summary>
        /// The response for this outcome: <c>200 OK</c> with <see cref="Session"/>, or the status each
        /// <see cref="BrowserSessionRefreshStatus"/> value names. A refused refresh is answered by
        /// <see cref="RefreshResult.ToRefusalHttpResult"/>, as the body refresh is.
        /// </summary>
        /// <returns>The result to return from the endpoint.</returns>
        public IResult ToHttpResult()
        {
            return Status switch
            {
                BrowserSessionRefreshStatus.Refreshed => Results.Ok(Session),
                BrowserSessionRefreshStatus.RequestRefused => Results.StatusCode(StatusCodes.Status403Forbidden),
                BrowserSessionRefreshStatus.NoSession => Results.BadRequest(),
                BrowserSessionRefreshStatus.RefreshRefused => RefreshResult.RefusalHttpResult(Refusal),
                _ => throw new UnreachableException($"{Status} is not a {nameof(BrowserSessionRefreshStatus)}."),
            };
        }

        internal static BrowserSessionRefreshResult Refreshed(BrowserSessionResponse session)
        {
            return new BrowserSessionRefreshResult(BrowserSessionRefreshStatus.Refreshed, session, refusal: null);
        }

        /// <summary>
        /// The outcome of a request that is not a <c>POST</c> from an allowed origin, refused before the service was asked.
        /// </summary>
        internal static BrowserSessionRefreshResult RequestRefused()
        {
            return new BrowserSessionRefreshResult(BrowserSessionRefreshStatus.RequestRefused, session: null, refusal: null);
        }

        /// <summary>
        /// The outcome of a request that carries no cookie, refused before the service was asked.
        /// </summary>
        internal static BrowserSessionRefreshResult NoSession()
        {
            return new BrowserSessionRefreshResult(BrowserSessionRefreshStatus.NoSession, session: null, refusal: null);
        }

        /// <summary>
        /// The outcome of a refresh the service refused, with the resolver's refusal when it gave a reason.
        /// </summary>
        internal static BrowserSessionRefreshResult RefreshRefused(RefreshRefusal? refusal)
        {
            return new BrowserSessionRefreshResult(BrowserSessionRefreshStatus.RefreshRefused, session: null, refusal);
        }
    }
}
