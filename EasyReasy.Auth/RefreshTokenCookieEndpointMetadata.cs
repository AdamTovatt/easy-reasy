using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace EasyReasy.Auth
{
    /// <summary>
    /// The endpoint metadata that makes a sign-in endpoint keep the refresh token in the <c>__Secure-refresh_token</c>
    /// cookie instead of its body, added by
    /// <see cref="RefreshTokenCookieEndpointConventionBuilderExtensions.WithRefreshTokenCookie"/>. The transport is
    /// chosen when the endpoint is mapped and read from the endpoint, never guessed from the request's headers.
    /// </summary>
    /// <remarks>
    /// Added only through <see cref="AddTo"/>, together with <see cref="RefreshTokenCookieSessionStartGate"/>, so every
    /// endpoint carrying it refuses a request the cookie may not serve before its handler starts a session.
    /// </remarks>
    internal sealed class RefreshTokenCookieEndpointMetadata
    {
        private static readonly RefreshTokenCookieEndpointMetadata Instance = new RefreshTokenCookieEndpointMetadata();

        private RefreshTokenCookieEndpointMetadata()
        {
        }

        /// <summary>
        /// Marks the endpoint to keep the refresh token in the cookie and gates it, the one way either is added.
        /// </summary>
        /// <param name="builder">The session-starting endpoint's builder.</param>
        internal static void AddTo(IEndpointConventionBuilder builder)
        {
            builder.Add(endpoint => endpoint.Metadata.Add(Instance));
            builder.AddEndpointFilter(RefreshTokenCookieSessionStartGate.Instance);
        }

        /// <summary>
        /// Whether the endpoint handling <paramref name="context"/> is marked to keep the refresh token in the cookie.
        /// </summary>
        internal static bool IsOn(HttpContext context)
        {
            return context.GetEndpoint()?.Metadata.GetMetadata<RefreshTokenCookieEndpointMetadata>() != null;
        }
    }
}
