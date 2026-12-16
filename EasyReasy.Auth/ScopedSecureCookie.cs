using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;
using Microsoft.Net.Http.Headers;
using System.Text;

namespace EasyReasy.Auth
{
    /// <summary>
    /// A cookie of one fixed name scoped to a list of path prefixes, with the attributes that make a token in it safe
    /// to honour: <c>HttpOnly</c>, <c>Secure</c>, <c>SameSite=Strict</c>, host-only, and <c>Path</c> set to
    /// <c>PathBase</c> plus each prefix. The one home of writing, clearing, the size limit and the single-occurrence
    /// read for every token cookie this package sets, so no rule exists twice; each cookie adds only its own read
    /// policy and lifetime.
    /// </summary>
    internal sealed class ScopedSecureCookie
    {
        /// <summary>
        /// The largest cookie, name and value together, that browsers are required to store. A larger one is
        /// dropped silently, so writing it would leave a session that does not work and no error anywhere.
        /// </summary>
        internal const int MaxCookieBytes = 4096;

        private readonly PathPrefixList _paths;
        private readonly string _description;
        private readonly string? _oversizeAdvice;

        /// <param name="name">The cookie's fixed name.</param>
        /// <param name="description">What the cookie is called in a message, such as <c>access-token</c>.</param>
        /// <param name="oversizeAdvice">The sentence that ends the message for a value too large, or <c>null</c>.</param>
        /// <param name="paths">The prefixes the cookie is written for and read under.</param>
        internal ScopedSecureCookie(string name, string description, string? oversizeAdvice, IEnumerable<string> paths)
        {
            Name = name;
            _description = description;
            _oversizeAdvice = oversizeAdvice;
            _paths = new PathPrefixList(paths);
        }

        /// <summary>
        /// The cookie's fixed name.
        /// </summary>
        internal string Name { get; }

        /// <summary>
        /// Whether any prefix is listed, so the cookie is read and may be written.
        /// </summary>
        internal bool IsEnabled => _paths.Prefixes.Count > 0;

        /// <summary>
        /// Returns the cookie's value when <paramref name="request"/> lies under a prefix and carries the cookie
        /// exactly once, or <c>null</c> otherwise. The caller applies its own read policy first.
        /// </summary>
        internal string? ReadSingle(HttpRequest request)
        {
            if (!_paths.Matches(request.Path))
            {
                return null;
            }

            // Parsed from the raw headers because Request.Cookies keeps only one of several same-named cookies. A
            // second one means a sibling subdomain may have tossed its own, and which one is the user's cannot be
            // told, so neither is used. The parser skips malformed neighbours rather than failing the whole header,
            // and names compare ordinally, as browsers store them.
            // OfType drops the null entries StringValues may hold. A Cookie header split across several fields
            // (HTTP/2 may send one per cookie) is parsed as one list.
            List<string> cookieHeaders = request.Headers.Cookie.OfType<string>().ToList();

            if (!CookieHeaderValue.TryParseList(cookieHeaders, out IList<CookieHeaderValue>? cookies))
            {
                return null;
            }

            CookieHeaderValue[] matches = cookies
                .Where(cookie => StringSegment.Equals(cookie.Name, Name, StringComparison.Ordinal))
                .ToArray();

            return matches.Length == 1 ? matches[0].Value.Value : null;
        }

        /// <summary>
        /// Measures the cookie's name and <paramref name="value"/> together against <see cref="MaxCookieBytes"/>.
        /// </summary>
        internal bool Fits(string value, out int cookieBytes)
        {
            cookieBytes = Encoding.UTF8.GetByteCount(Name) + Encoding.UTF8.GetByteCount(value);
            return cookieBytes <= MaxCookieBytes;
        }

        /// <summary>
        /// The sentence naming the size and the limit, shared by the exception and any log entry so they cannot drift.
        /// </summary>
        internal string DescribeOversized(int cookieBytes)
        {
            return $"The {_description} cookie would be {cookieBytes} bytes (name and value), over the {MaxCookieBytes}-byte limit browsers store.";
        }

        /// <summary>
        /// Appends one <c>Set-Cookie</c> header per prefix carrying <paramref name="value"/> for
        /// <paramref name="maxAgeSeconds"/>.
        /// </summary>
        /// <exception cref="InvalidOperationException">
        /// Thrown, before anything is written, when the cookie would exceed <see cref="MaxCookieBytes"/>.
        /// </exception>
        internal void Write(HttpContext context, string value, long maxAgeSeconds)
        {
            if (!Fits(value, out int cookieBytes))
            {
                string advice = _oversizeAdvice is null ? "" : $" {_oversizeAdvice}";
                throw new InvalidOperationException($"{DescribeOversized(cookieBytes)} A browser would drop it silently.{advice}");
            }

            foreach (PathString path in _paths.Prefixes)
            {
                AppendCookie(context, value, TimeSpan.FromSeconds(maxAgeSeconds), path);
            }
        }

        /// <summary>
        /// Appends one <c>Set-Cookie</c> header per prefix that expires the cookie at once.
        /// </summary>
        internal void Clear(HttpContext context)
        {
            foreach (PathString path in _paths.Prefixes)
            {
                AppendCookie(context, value: "", TimeSpan.Zero, path);
            }
        }

        /// <summary>
        /// Returns the whole seconds from now on <paramref name="timeProvider"/> until <paramref name="expiresAt"/>,
        /// never negative, so a cookie never outlives the token it carries.
        /// </summary>
        internal static long SecondsUntil(DateTimeOffset expiresAt, TimeProvider timeProvider)
        {
            double secondsLeft = Math.Floor((expiresAt - timeProvider.GetUtcNow()).TotalSeconds);
            return secondsLeft > 0 ? (long)secondsLeft : 0;
        }

        /// <summary>
        /// Appends one <c>Set-Cookie</c> header with the fixed attributes.
        /// </summary>
        /// <remarks>
        /// Written as a raw header rather than through <c>Response.Cookies</c>, so a consumer's cookie policy
        /// middleware cannot drop it for consent or strip <c>Secure</c>: the attributes are the contract.
        /// </remarks>
        private void AppendCookie(HttpContext context, string value, TimeSpan maxAge, PathString path)
        {
            SetCookieHeaderValue cookie = new SetCookieHeaderValue(Name, value)
            {
                // Max-Age rather than Expires, so a client clock that is off cannot move the expiry.
                MaxAge = maxAge,

                // The browser matches the full URL path, while the reader compares Request.Path, which excludes
                // PathBase. No Domain, so the cookie is host-only and no sibling subdomain receives it.
                Path = context.Request.PathBase.Add(path).ToUriComponent(),
                Secure = true,
                HttpOnly = true,
                SameSite = Microsoft.Net.Http.Headers.SameSiteMode.Strict,
            };

            context.Response.Headers.Append(HeaderNames.SetCookie, cookie.ToString());
        }
    }
}
