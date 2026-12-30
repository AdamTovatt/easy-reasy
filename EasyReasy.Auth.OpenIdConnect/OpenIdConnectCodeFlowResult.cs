using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;

namespace EasyReasy.Auth.OpenIdConnect
{
    /// <summary>
    /// The outcome of <see cref="OpenIdConnectCodeFlow.CompleteAsync"/>, for a provider package to map to its own result:
    /// success, the package's own refusal, or the flow's failure reason. An application uses
    /// <see cref="IOpenIdConnectAuthService"/> and its <see cref="OpenIdConnectAuthCompletionResult"/> instead.
    /// </summary>
    /// <typeparam name="TProviderRefusal">What the package's own rules refuse an account with.</typeparam>
    public sealed class OpenIdConnectCodeFlowResult<TProviderRefusal>
        where TProviderRefusal : class
    {
        private OpenIdConnectCodeFlowResult(
            OpenIdConnectAuthFailureReason? failureReason,
            TProviderRefusal? providerRefusal,
            OpenIdConnectUserInfo? userInfo,
            string? idToken,
            string? idTokenSigningKey,
            DateTimeOffset? beganAt)
        {
            FailureReason = failureReason;
            ProviderRefusal = providerRefusal;
            UserInfo = userInfo;
            IdToken = idToken;
            IdTokenSigningKey = idTokenSigningKey;
            BeganAt = beganAt;
        }

        /// <summary>
        /// Whether every check passed, the package's own rules included, and this completion is the flow's one.
        /// </summary>
        [MemberNotNullWhen(true, nameof(UserInfo), nameof(IdToken), nameof(IdTokenSigningKey), nameof(BeganAt))]
        public bool Success => FailureReason == null && ProviderRefusal == null;

        /// <summary>
        /// Why the flow itself refused the completion. Null on success and when <see cref="ProviderRefusal"/> is set.
        /// </summary>
        public OpenIdConnectAuthFailureReason? FailureReason { get; }

        /// <summary>
        /// What the package's own rules refused the account with, exactly as they returned it. Null on success and when
        /// <see cref="FailureReason"/> is set.
        /// </summary>
        [JsonIgnore]
        public TProviderRefusal? ProviderRefusal { get; }

        /// <summary>
        /// The identity in the ID token, populated on success, on a refusal by the package's rules, and on a refusal of a
        /// genuine account by the flow's (identity, sign-in time, <c>acr</c>, <c>amr</c>, required claims, a flow already
        /// completed), so the package can name the account in its refusal. Null when the state, the cookie, the caller
        /// binding, the response, the provider, the code or the token failed. Never act on it unless <see cref="Success"/>
        /// is true. Personal data, so it is left out of <see cref="ToString"/> and of JSON serialization.
        /// </summary>
        [JsonIgnore]
        public OpenIdConnectUserInfo? UserInfo { get; }

        /// <summary>
        /// The raw ID token, exactly as the token endpoint returned it. Only populated when <see cref="Success"/> is true.
        /// A bearer credential until it expires: never log it or send it to a browser.
        /// </summary>
        [JsonIgnore]
        public string? IdToken { get; }

        /// <summary>
        /// The provider's public key <see cref="IdToken"/> was verified with, as JWK JSON. Only populated when
        /// <see cref="Success"/> is true. See <see cref="OpenIdConnectAuthCompletionResult.IdTokenSigningKey"/>.
        /// </summary>
        [JsonIgnore]
        public string? IdTokenSigningKey { get; }

        /// <summary>
        /// When the flow's Begin ran, as sealed in its state. Only populated when <see cref="Success"/> is true. See
        /// <see cref="OpenIdConnectAuthCompletionResult.BeganAt"/>.
        /// </summary>
        public DateTimeOffset? BeganAt { get; }

        internal static OpenIdConnectCodeFlowResult<TProviderRefusal> Succeeded(OpenIdConnectUserInfo userInfo, string idToken, string idTokenSigningKey, DateTimeOffset beganAt)
        {
            return new OpenIdConnectCodeFlowResult<TProviderRefusal>(null, null, userInfo, idToken, idTokenSigningKey, beganAt);
        }

        internal static OpenIdConnectCodeFlowResult<TProviderRefusal> RefusedByProvider(TProviderRefusal refusal, OpenIdConnectUserInfo userInfo)
        {
            return new OpenIdConnectCodeFlowResult<TProviderRefusal>(null, refusal, userInfo, null, null, null);
        }

        internal static OpenIdConnectCodeFlowResult<TProviderRefusal> Refused(OpenIdConnectAuthFailureReason reason, OpenIdConnectUserInfo userInfo)
        {
            return new OpenIdConnectCodeFlowResult<TProviderRefusal>(reason, null, userInfo, null, null, null);
        }

        internal static OpenIdConnectCodeFlowResult<TProviderRefusal> Failed(OpenIdConnectAuthFailureReason reason)
        {
            return new OpenIdConnectCodeFlowResult<TProviderRefusal>(reason, null, null, null, null, null);
        }

        /// <summary>
        /// Describes the outcome without the identity, the package's refusal or the ID token, so the result is safe to
        /// log.
        /// </summary>
        /// <returns>The outcome, and the failure reason when the flow gave one.</returns>
        public override string ToString()
        {
            string outcome = Success
                ? $"{nameof(Success)} = true"
                : $"{nameof(Success)} = false, {(FailureReason is OpenIdConnectAuthFailureReason reason ? $"{nameof(FailureReason)} = {reason}" : $"{nameof(ProviderRefusal)} = set")}";
            return $"OpenIdConnectCodeFlowResult {{ {outcome} }}";
        }
    }
}
