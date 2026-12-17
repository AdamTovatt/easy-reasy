using Microsoft.AspNetCore.Builder;

namespace EasyReasy.Auth
{
    /// <summary>
    /// Extension methods that choose, when an endpoint is mapped, that it keeps the refresh token in the
    /// <c>__Secure-refresh_token</c> cookie.
    /// </summary>
    public static class RefreshTokenCookieEndpointConventionBuilderExtensions
    {
        /// <summary>
        /// Makes a sign-in endpoint built on <see cref="ExternalSignInEndpoint.HandleAsync"/> (every provider
        /// package's sign-in) keep the refresh token in the <c>__Secure-refresh_token</c> cookie and answer with a
        /// <see cref="BrowserSessionResponse"/>, which has no refresh token, instead of an <see cref="AuthResponse"/>.
        /// </summary>
        /// <remarks>
        /// Requires <see cref="EasyReasyAuthOptions.RefreshTokenCookie"/> and a registered
        /// <see cref="IRefreshTokenStore"/>; the application fails to start without them. The endpoint need not sit under
        /// <see cref="RefreshTokenCookieOptions.Path"/>, since its <c>Set-Cookie</c> carries the path. Map the same
        /// sign-in without this call to keep answering native clients with the refresh token in the body.
        /// <para>
        /// The endpoint answers <c>403 Forbidden</c>, before its handler runs, to any request but a <c>POST</c> carrying
        /// exactly one <c>Origin</c> header that is one of <see cref="RefreshTokenCookieOptions.AllowedOrigins"/>, the
        /// rule the cookie is read by: no credential is checked, no session is started and no audit hook fires, since a
        /// cookie set for another page could never be read back. The check is an endpoint filter added where this is
        /// called, so a filter of your own chained before the call runs before it, and one chained after runs after.
        /// Like any endpoint filter it runs once the request's parameters are bound, so a body that does not bind is
        /// still answered with its 400.
        /// </para>
        /// </remarks>
        /// <typeparam name="TBuilder">The endpoint convention builder's type.</typeparam>
        /// <param name="builder">The sign-in endpoint's builder, as a provider package's mapping returns it.</param>
        /// <returns>The builder for chaining.</returns>
        public static TBuilder WithRefreshTokenCookie<TBuilder>(this TBuilder builder)
            where TBuilder : IEndpointConventionBuilder
        {
            ArgumentNullException.ThrowIfNull(builder);
            RefreshTokenCookieEndpointMetadata.AddTo(builder);
            return builder;
        }
    }
}
