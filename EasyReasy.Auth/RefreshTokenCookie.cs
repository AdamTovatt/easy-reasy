using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;
using Microsoft.Net.Http.Headers;

namespace EasyReasy.Auth
{
    /// <summary>
    /// The <c>__Secure-refresh_token</c> cookie: keeps a browser session's refresh token where no script can read it,
    /// scoped to <see cref="RefreshTokenCookieOptions.Path"/>, and read or written only on a <c>POST</c> from an
    /// allowed origin.
    /// </summary>
    /// <remarks>
    /// The cross-site request check is <see cref="MayServe"/>, which <see cref="TryReadToken"/>, <see cref="Write"/>
    /// and <see cref="Clear"/> all call, so every reader and writer gets it, an application's own endpoint included: there is no way to read
    /// or write the token without it. <see cref="AuthServiceCollectionExtensions"/> registers one instance, disabled
    /// when the option is off.
    /// </remarks>
    internal sealed class RefreshTokenCookie
    {
        /// <summary>
        /// The cookie's fixed name. The <c>__Secure-</c> prefix makes a browser refuse it unless it is set with
        /// <c>Secure</c> from a secure origin, which <c>http://localhost</c> counts as.
        /// </summary>
        internal const string CookieName = "__Secure-refresh_token";

        /// <summary>
        /// The option's name as every message about the cookie gives it.
        /// </summary>
        internal const string OptionName = $"{nameof(EasyReasyAuthOptions)}.{nameof(EasyReasyAuthOptions.RefreshTokenCookie)}";

        /// <summary>
        /// The sentence every message gives when the option is off.
        /// </summary>
        internal const string OptionNotSetProblem =
            $"{OptionName} is not set. Set its {nameof(RefreshTokenCookieOptions.Path)} and {nameof(RefreshTokenCookieOptions.AllowedOrigins)} in {nameof(AuthServiceCollectionExtensions.AddEasyReasyAuth)}.";

        /// <summary>
        /// The sentence every message gives when the refresh token service or store the cookie needs is missing.
        /// </summary>
        internal const string RegisterRefreshTokenServiceAdvice =
            $"Register the refresh token service with builder.Services.AddRefreshTokenService<MyRefreshTokenStore>(), which adds {nameof(IRefreshTokenService)} and {nameof(IRefreshTokenStore)}.";

        private readonly ScopedSecureCookie _cookie;
        private readonly HashSet<string> _allowedOrigins;

        internal RefreshTokenCookie(RefreshTokenCookieOptions? options)
        {
            // Typed, since a bare null would convert to an empty PathString through its conversion from string.
            Path = options is null ? (PathString?)null : new PathString(options.Path);
            _cookie = new ScopedSecureCookie(CookieName, "refresh-token", oversizeAdvice: null, options is null ? [] : [options.Path]);
            _allowedOrigins = new HashSet<string>(StringComparer.Ordinal);

            foreach (string origin in options?.AllowedOrigins ?? [])
            {
                if (BrowserOrigin.TryNormalize(origin, out string normalized))
                {
                    _allowedOrigins.Add(normalized);
                }
            }
        }

        /// <summary>
        /// Returns the cookie <c>AddEasyReasyAuth</c> registered when the option is set, or <c>null</c> when it is off
        /// or <c>AddEasyReasyAuth</c> was not called.
        /// </summary>
        /// <param name="context">The HTTP context of the current request.</param>
        internal static RefreshTokenCookie? FindEnabled(HttpContext context)
        {
            RefreshTokenCookie? cookie = context.RequestServices?.GetService<RefreshTokenCookie>();
            return cookie?.IsEnabled == true ? cookie : null;
        }

        /// <summary>
        /// Returns the registered cookie, throwing rather than letting a caller silently fall back to another
        /// transport when the option is off.
        /// </summary>
        /// <param name="context">The HTTP context of the current request.</param>
        /// <param name="callerName">What needs the cookie, as the message names it.</param>
        internal static RefreshTokenCookie GetEnabled(HttpContext context, string callerName)
        {
            return FindEnabled(context)
                ?? throw new InvalidOperationException(
                    $"{callerName} needs the refresh-token cookie, but {OptionNotSetProblem} " +
                    $"Check {nameof(RefreshTokenCookieHttpContextExtensions.IsRefreshTokenCookieEnabled)} first in code that runs either way.");
        }

        /// <summary>
        /// Whether the option is set, so the cookie may be written and read.
        /// </summary>
        internal bool IsEnabled => _cookie.IsEnabled;

        /// <summary>
        /// The path the cookie is scoped to, or <c>null</c> when the option is off.
        /// </summary>
        internal PathString? Path { get; }

        /// <summary>
        /// Whether the cookie may serve <paramref name="request"/>, to be read or written: the option is on, and the
        /// request is a <c>POST</c> carrying exactly one <c>Origin</c> header, naming an allowed origin. The one home of
        /// that rule, for the cookie's read and write, the sign-in gate and
        /// <see cref="RefreshTokenCookieHttpContextExtensions.CanSetRefreshTokenCookie"/>.
        /// </summary>
        /// <remarks>
        /// <c>SameSite=Strict</c> keeps the cookie off requests from other sites, but a same-site page (a sibling
        /// subdomain counts) can still make the browser send it. A browser always sends <c>Origin</c> on a
        /// <c>POST</c>, and a page cannot forge it, so naming the allowed pages here refuses those too. Only
        /// <c>POST</c>, because a sign-in, a refresh and a sign-out change state, and a <c>GET</c> may carry no
        /// <c>Origin</c>. Writing is held to the same rule as reading, since a cookie written for a page outside the
        /// list could never be read back: its session would die at the first refresh.
        /// </remarks>
        /// <param name="request">The request to check.</param>
        internal bool MayServe(HttpRequest request)
        {
            if (!IsEnabled || !HttpMethods.IsPost(request.Method))
            {
                return false;
            }

            StringValues origins = request.Headers[HeaderNames.Origin];

            return origins.Count == 1
                && BrowserOrigin.TryNormalize(origins[0], out string origin)
                && _allowedOrigins.Contains(origin);
        }

        /// <summary>
        /// Throws unless the cookie may serve <paramref name="request"/>, so no path writes it for a request
        /// <see cref="MayServe"/> refuses, even one whose endpoint was not gated.
        /// </summary>
        /// <exception cref="InvalidOperationException">Thrown when <see cref="MayServe"/> refuses the request.</exception>
        private void ThrowUnlessMayServe(HttpRequest request)
        {
            if (!MayServe(request))
            {
                throw new InvalidOperationException(
                    $"The refresh-token cookie is written only on a POST carrying exactly one Origin header that is one of {OptionName}.{nameof(RefreshTokenCookieOptions.AllowedOrigins)}, " +
                    "since a cookie set for another page could never be read back and its session would end at the first refresh. " +
                    $"Check {nameof(RefreshTokenCookieHttpContextExtensions.CanSetRefreshTokenCookie)} before starting the session, and refuse the request when it is false.");
            }
        }

        /// <summary>
        /// Reads the refresh token of a request the cookie may serve, as <see cref="MayServe"/> decides.
        /// </summary>
        /// <param name="request">The request to read.</param>
        /// <param name="token">The token when the request carries the cookie exactly once, otherwise <c>null</c>.</param>
        /// <returns><c>false</c> when the cookie must not serve the request, which then must change nothing.</returns>
        /// <exception cref="InvalidOperationException">
        /// Thrown when the request lies outside <see cref="Path"/>, where the browser never sends the cookie: an
        /// endpoint there would see every session as missing, and expiring the cookie would end the real one.
        /// </exception>
        internal bool TryReadToken(HttpRequest request, out string? token)
        {
            token = null;

            if (!IsEnabled)
            {
                return false;
            }

            if (Path is PathString path && !request.Path.StartsWithSegments(path))
            {
                throw new InvalidOperationException(
                    $"The refresh-token cookie was read at \"{request.Path.Value}\", outside its path \"{path.Value}\", where the browser never sends it. " +
                    $"Map the endpoint that refreshes or signs out from the cookie under {OptionName}.{nameof(RefreshTokenCookieOptions.Path)}.");
            }

            if (!MayServe(request))
            {
                return false;
            }

            string? value = _cookie.ReadSingle(request);
            token = string.IsNullOrEmpty(value) ? null : value;
            return true;
        }

        /// <summary>
        /// Appends the <c>Set-Cookie</c> header carrying <paramref name="refreshToken"/>, living until
        /// <paramref name="expiresAt"/> as measured on <paramref name="timeProvider"/>.
        /// </summary>
        /// <exception cref="InvalidOperationException">
        /// Thrown when the cookie may not serve the request (<see cref="MayServe"/>), or would exceed the size browsers
        /// store.
        /// </exception>
        internal void Write(HttpContext context, string refreshToken, DateTimeOffset expiresAt, TimeProvider timeProvider)
        {
            ThrowUnlessMayServe(context.Request);
            _cookie.Write(context, refreshToken, ScopedSecureCookie.SecondsUntil(expiresAt, timeProvider));
        }

        /// <summary>
        /// Appends the <c>Set-Cookie</c> header that expires the cookie at once.
        /// </summary>
        /// <exception cref="InvalidOperationException">
        /// Thrown when the cookie may not serve the request (<see cref="MayServe"/>): another page must not end the
        /// session either.
        /// </exception>
        internal void Clear(HttpContext context)
        {
            ThrowUnlessMayServe(context.Request);
            _cookie.Clear(context);
        }
    }
}
