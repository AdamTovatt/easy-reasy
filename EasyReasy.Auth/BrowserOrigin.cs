namespace EasyReasy.Auth
{
    /// <summary>
    /// The rule for an origin as a browser serializes it in the <c>Origin</c> header: an http or https scheme, a host,
    /// and a port only when it is not the scheme's default, with nothing after it. The one home of that rule for the
    /// startup check of <see cref="RefreshTokenCookieOptions.AllowedOrigins"/> and the refresh-token cookie's read.
    /// </summary>
    internal static class BrowserOrigin
    {
        /// <summary>
        /// Parses <paramref name="origin"/> and returns its lower-case serialized form, or <c>false</c> when it is not
        /// an origin a browser would send.
        /// </summary>
        internal static bool TryNormalize(string? origin, out string normalized)
        {
            normalized = "";

            if (string.IsNullOrEmpty(origin) || !Uri.TryCreate(origin, UriKind.Absolute, out Uri? uri))
            {
                return false;
            }

            if (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
            {
                return false;
            }

            // GetLeftPart drops a default port and lower-cases the scheme and host, so comparing it with the input
            // ignoring case rejects anything after the authority (a path, a trailing '/', a query or fragment), user
            // info, and a port written out although it is the default, none of which a browser sends.
            string authority = uri.GetLeftPart(UriPartial.Authority);

            if (!string.IsNullOrEmpty(uri.UserInfo) || !string.Equals(authority, origin, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            // A browser sends an internationalized host in its ASCII (punycode) form, so a host written in Unicode is
            // compared in that form too. Only a DNS name has one: an IP literal keeps its brackets as written.
            string host = uri.HostNameType == UriHostNameType.Dns ? uri.IdnHost : uri.Host;
            string port = uri.IsDefaultPort ? "" : $":{uri.Port}";
            normalized = $"{uri.Scheme}://{host}{port}".ToLowerInvariant();
            return true;
        }
    }
}
