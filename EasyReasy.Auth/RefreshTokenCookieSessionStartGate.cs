using Microsoft.AspNetCore.Http;

namespace EasyReasy.Auth
{
    /// <summary>
    /// The endpoint filter on every endpoint that starts a session kept in the <c>__Secure-refresh_token</c> cookie: it
    /// answers <c>403 Forbidden</c>, before the handler runs, to a request the cookie may not serve (not a <c>POST</c>
    /// from an allowed origin), so no credential is checked, no refresh-token family is created and no audit hook fires
    /// for a session whose cookie could never be read back.
    /// </summary>
    /// <remarks>
    /// Added only by <see cref="RefreshTokenCookieEndpointMetadata.AddTo"/>, together with the transport marker. The
    /// cookie's write refuses such a request too, as the last line should a session reach it another way. It runs once
    /// the request's parameters are bound, as every endpoint filter does, so a body that does not bind gets its 400
    /// first; nothing is checked or started either way.
    /// </remarks>
    internal sealed class RefreshTokenCookieSessionStartGate : IEndpointFilter
    {
        internal static readonly RefreshTokenCookieSessionStartGate Instance = new RefreshTokenCookieSessionStartGate();

        private RefreshTokenCookieSessionStartGate()
        {
        }

        /// <inheritdoc />
        public ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
        {
            // With the option off the start-up check fails the application, so the handler's own message stands.
            RefreshTokenCookie? cookie = RefreshTokenCookie.FindEnabled(context.HttpContext);

            if (cookie is null || cookie.MayServe(context.HttpContext.Request))
            {
                return next(context);
            }

            context.HttpContext.SetNoStoreCacheControl();
            return ValueTask.FromResult<object?>(Results.StatusCode(StatusCodes.Status403Forbidden));
        }
    }
}
