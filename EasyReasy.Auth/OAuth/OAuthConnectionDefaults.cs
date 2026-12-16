namespace EasyReasy.Auth
{
    /// <summary>
    /// Names for the OAuth connection's bearer scheme, as <c>JwtBearerDefaults</c> names the app's own.
    /// </summary>
    public static class OAuthConnectionDefaults
    {
        /// <summary>
        /// The authentication scheme a connection's access token is validated by: tokens the OAuth authorization server
        /// issues, signed with a key of their own and carrying <see cref="OAuthServerOptions.Resource"/> as their
        /// audience. <c>AddEasyReasyAuth</c> registers it, and endpoints opened with
        /// <see cref="OAuthClientEndpointConventionBuilderExtensions.AllowOAuthClients{TBuilder}(TBuilder)"/> or
        /// <see cref="AllowOAuthClientsAttribute"/> run it beside the app's own bearer. Name it to authenticate a
        /// connection's token from code of your own, such as
        /// <c>HttpContext.AuthenticateAsync(OAuthConnectionDefaults.AuthenticationScheme)</c> in a handler that is not
        /// an endpoint.
        /// </summary>
        public const string AuthenticationScheme = "EasyReasyOAuthConnection";
    }
}
