using Microsoft.AspNetCore.Http;

namespace EasyReasy.Auth
{
    /// <summary>
    /// The endpoint metadata that makes a sign-in endpoint keep the refresh token in the <c>__Secure-refresh_token</c>
    /// cookie instead of its body, added by
    /// <see cref="RefreshTokenCookieEndpointConventionBuilderExtensions.WithRefreshTokenCookie"/>. The transport is
    /// chosen when the endpoint is mapped and read from the endpoint, never guessed from the request's headers.
    /// </summary>
    internal sealed class RefreshTokenCookieEndpointMetadata
    {
        internal static readonly RefreshTokenCookieEndpointMetadata Instance = new RefreshTokenCookieEndpointMetadata();

        private RefreshTokenCookieEndpointMetadata()
        {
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
