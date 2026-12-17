using System.Net.Http.Headers;

namespace EasyReasy.Auth
{
    /// <summary>
    /// How long a response may be reused by its cache headers (RFC 9111): the one place those rules are read, for a
    /// caller that keeps what another server sent.
    /// </summary>
    internal static class HttpFreshness
    {
        /// <summary>
        /// How long from now the response may be reused without asking its server again.
        /// </summary>
        /// <remarks>
        /// <c>Cache-Control: no-store</c> or <c>no-cache</c> (with or without field names) is zero, and so is a
        /// <c>Cache-Control</c> that does not parse, since it may carry either and cannot be read. Otherwise the
        /// freshness lifetime is <c>max-age</c>, or else <c>Expires</c> less <c>Date</c> (the time the response arrived
        /// when it has no <c>Date</c>), less the <c>Age</c> it already had, and never below zero. An <c>Expires</c> that
        /// is not a valid date is already past (RFC 9111 section 5.3). <c>s-maxage</c>, <c>private</c> and
        /// <c>public</c> are not read: the caller keeps a response for itself, not as a shared cache does for others.
        /// </remarks>
        /// <param name="response">The response.</param>
        /// <param name="receivedAt">When the response arrived, on the caller's clock.</param>
        /// <returns>The time it may be reused, zero when it must not be, or null when its headers do not say.</returns>
        public static TimeSpan? RemainingLifetime(BoundedHttpResponse response, DateTimeOffset receivedAt)
        {
            // A header with one malformed directive parses to nothing at all, so a "no-store" beside it would be lost.
            CacheControlHeaderValue? cacheControl = response.Headers.CacheControl;
            if (cacheControl == null && response.Headers.NonValidated.Contains("Cache-Control"))
            {
                return TimeSpan.Zero;
            }

            if (cacheControl != null && (cacheControl.NoStore || cacheControl.NoCache))
            {
                return TimeSpan.Zero;
            }

            TimeSpan freshnessLifetime;
            if (cacheControl?.MaxAge is TimeSpan maxAge)
            {
                freshnessLifetime = maxAge;
            }
            else if (response.ContentHeaders.NonValidated.Contains("Expires"))
            {
                if (response.ContentHeaders.Expires is not DateTimeOffset expires)
                {
                    return TimeSpan.Zero;
                }

                freshnessLifetime = expires - (response.Headers.Date ?? receivedAt);
            }
            else
            {
                return null;
            }

            TimeSpan remaining = freshnessLifetime - (response.Headers.Age ?? TimeSpan.Zero);
            return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
        }
    }
}
