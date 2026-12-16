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
        /// sign-in without this call to keep answering native clients with the refresh token in the body. An endpoint
        /// that does not issue a session through the library is not changed by it.
        /// </remarks>
        /// <typeparam name="TBuilder">The endpoint convention builder's type.</typeparam>
        /// <param name="builder">The sign-in endpoint's builder, as a provider package's mapping returns it.</param>
        /// <returns>The builder for chaining.</returns>
        public static TBuilder WithRefreshTokenCookie<TBuilder>(this TBuilder builder)
            where TBuilder : IEndpointConventionBuilder
        {
            ArgumentNullException.ThrowIfNull(builder);
            builder.Add(endpoint => endpoint.Metadata.Add(RefreshTokenCookieEndpointMetadata.Instance));
            return builder;
        }
    }
}
