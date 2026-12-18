namespace EasyReasy.Auth
{
    /// <summary>
    /// The endpoint metadata on the cookie's own routes, the group
    /// <see cref="AuthApplicationBuilderExtensions.AddRefreshTokenCookieEndpoints"/> maps under
    /// <see cref="RefreshTokenCookieOptions.Path"/>: its sign-in, refresh and sign-out. The start-up check lets these, and
    /// only these of the library's routes, sit under the path, and requires the store they read the token's expiry from.
    /// </summary>
    /// <remarks>
    /// Kept apart from <see cref="RefreshTokenCookieEndpointMetadata"/>, the transport marker every session-starting
    /// endpoint carries with its gate, since the refresh and sign-out start no session and must not be gated.
    /// </remarks>
    internal sealed class RefreshTokenCookieOwnRouteMetadata
    {
        internal static readonly RefreshTokenCookieOwnRouteMetadata Instance = new RefreshTokenCookieOwnRouteMetadata();

        private RefreshTokenCookieOwnRouteMetadata()
        {
        }
    }
}
