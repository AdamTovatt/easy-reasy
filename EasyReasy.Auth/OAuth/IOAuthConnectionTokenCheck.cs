namespace EasyReasy.Auth
{
    /// <summary>
    /// Tells an OAuth connection's access token from any other bearer token, for an application that authenticates
    /// requests from a handler of its own and must pick between its own scheme and
    /// <see cref="OAuthConnectionDefaults.AuthenticationScheme"/>. Registered by
    /// <see cref="AuthServiceCollectionExtensions.AddEasyReasyAuth(Microsoft.Extensions.DependencyInjection.IServiceCollection, string, Action{EasyReasyAuthOptions}?)"/>.
    /// </summary>
    public interface IOAuthConnectionTokenCheck
    {
        /// <summary>
        /// Whether a raw bearer token is a connection's access token: a JWT whose signature holds under the key this
        /// application signs connection tokens with. Route a token this answers true for to
        /// <see cref="OAuthConnectionDefaults.AuthenticationScheme"/>, and any other to your own scheme.
        /// </summary>
        /// <remarks>
        /// It checks the signature only, never the lifetime, issuer or audience, so an expired connection token still
        /// counts and the connection scheme refuses it with its reason. It is a routing check, not authentication:
        /// authenticate with the scheme it picks. An application's own token, signed with its secret rather than the
        /// connection key, is not a connection token, and neither is anything that is not a JWT.
        /// </remarks>
        /// <param name="bearerToken">The token as the request carried it, without the <c>Bearer</c> prefix, or null
        /// when there is none.</param>
        /// <returns>Whether it is a connection's access token.</returns>
        bool IsConnectionToken(string? bearerToken);
    }
}
