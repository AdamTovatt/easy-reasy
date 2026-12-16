namespace EasyReasy.Auth
{
    /// <summary>
    /// <see cref="IOAuthConnectionTokenCheck"/> over the key <see cref="JwtSigningSettings"/> signs connection tokens
    /// with.
    /// </summary>
    internal sealed class OAuthConnectionTokenCheck : IOAuthConnectionTokenCheck
    {
        private readonly JwtSigningSettings _signing;

        /// <summary>
        /// Initializes the check.
        /// </summary>
        /// <param name="signing">The signing settings <c>AddEasyReasyAuth</c> registered.</param>
        public OAuthConnectionTokenCheck(JwtSigningSettings signing)
        {
            _signing = signing;
        }

        /// <inheritdoc/>
        public bool IsConnectionToken(string? bearerToken)
        {
            return !string.IsNullOrEmpty(bearerToken) && _signing.IsSignedWithConnectionKey(bearerToken);
        }
    }
}
