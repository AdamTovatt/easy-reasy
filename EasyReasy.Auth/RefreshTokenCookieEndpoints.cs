using Microsoft.AspNetCore.Builder;

namespace EasyReasy.Auth
{
    /// <summary>
    /// The endpoints <see cref="AuthApplicationBuilderExtensions.AddRefreshTokenCookieEndpoints"/> mapped under
    /// <see cref="RefreshTokenCookieOptions.Path"/>, one builder each, so the application can add its own metadata to
    /// one endpoint (a rate limiting policy, say) without matching paths.
    /// </summary>
    public sealed class RefreshTokenCookieEndpoints
    {
        /// <summary>
        /// The username/password sign-in at <c>POST {Path}/login</c>, or <c>null</c> when it was not mapped.
        /// </summary>
        public required RouteHandlerBuilder? Login { get; init; }

        /// <summary>
        /// The refresh at <c>POST {Path}/refresh</c>.
        /// </summary>
        public required RouteHandlerBuilder Refresh { get; init; }

        /// <summary>
        /// The sign-out at <c>POST {Path}/logout</c>.
        /// </summary>
        public required RouteHandlerBuilder SignOut { get; init; }
    }
}
