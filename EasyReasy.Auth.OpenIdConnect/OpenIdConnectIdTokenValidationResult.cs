using System.Diagnostics.CodeAnalysis;

namespace EasyReasy.Auth.OpenIdConnect
{
    /// <summary>
    /// The outcome of validating an ID token: the token, the identity it carries and the key it was verified with, or why
    /// there is no valid token, which may be a step before it (the state, the cookie, the code).
    /// </summary>
    internal sealed class OpenIdConnectIdTokenValidationResult
    {
        private OpenIdConnectIdTokenValidationResult(OpenIdConnectUserInfo? userInfo, string? idToken, string? signingKey, OpenIdConnectAuthFailureReason? failureReason)
        {
            UserInfo = userInfo;
            IdToken = idToken;
            SigningKey = signingKey;
            FailureReason = failureReason;
        }

        /// <summary>
        /// Whether the token is valid.
        /// </summary>
        [MemberNotNullWhen(true, nameof(UserInfo), nameof(IdToken), nameof(SigningKey))]
        [MemberNotNullWhen(false, nameof(FailureReason))]
        public bool IsValid => FailureReason == null;

        /// <summary>
        /// The identity in a valid token.
        /// </summary>
        public OpenIdConnectUserInfo? UserInfo { get; }

        /// <summary>
        /// The raw valid token.
        /// </summary>
        public string? IdToken { get; }

        /// <summary>
        /// The public key a valid token's signature verified with, as JWK JSON.
        /// </summary>
        public string? SigningKey { get; }

        /// <summary>
        /// Why the token is not valid.
        /// </summary>
        public OpenIdConnectAuthFailureReason? FailureReason { get; }

        /// <summary>
        /// Creates the result for a valid token.
        /// </summary>
        /// <param name="userInfo">The identity it carries.</param>
        /// <param name="idToken">The raw token.</param>
        /// <param name="signingKey">The public key it verified with, as JWK JSON.</param>
        /// <returns>A valid result.</returns>
        public static OpenIdConnectIdTokenValidationResult Valid(OpenIdConnectUserInfo userInfo, string idToken, string signingKey) => new OpenIdConnectIdTokenValidationResult(userInfo, idToken, signingKey, null);

        /// <summary>
        /// Creates the result for no valid token.
        /// </summary>
        /// <param name="reason">Why there is none.</param>
        /// <returns>An invalid result.</returns>
        public static OpenIdConnectIdTokenValidationResult Invalid(OpenIdConnectAuthFailureReason reason) => new OpenIdConnectIdTokenValidationResult(null, null, null, reason);
    }
}
