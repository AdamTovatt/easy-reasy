using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;

namespace EasyReasy.Auth.OpenIdConnect
{
    /// <summary>
    /// The outcome of <see cref="OpenIdConnectCodeFlow.CompleteAsync"/>, for a provider package to map to its own result:
    /// success, the package's own refusal, or the flow's failure reason. An application uses
    /// <see cref="IOpenIdConnectAuthService"/> and its <see cref="OpenIdConnectAuthCompletionResult"/> instead.
    /// </summary>
    /// <typeparam name="TIdentity">The package's own type for an account.</typeparam>
    /// <typeparam name="TRefusal">What the package's own rules refuse with.</typeparam>
    public sealed class OpenIdConnectCodeFlowResult<TIdentity, TRefusal>
        where TIdentity : class
        where TRefusal : class
    {
        private OpenIdConnectCodeFlowResult(
            OpenIdConnectAuthFailureReason? failureReason,
            TRefusal? providerRefusal,
            TIdentity? identity,
            string? idToken,
            string? idTokenSigningKey,
            DateTimeOffset? beganAt)
        {
            FailureReason = failureReason;
            ProviderRefusal = providerRefusal;
            Identity = identity;
            IdToken = idToken;
            IdTokenSigningKey = idTokenSigningKey;
            BeganAt = beganAt;
        }

        /// <summary>
        /// Whether every check passed, the package's own rules included, and this completion is the flow's one.
        /// </summary>
        [MemberNotNullWhen(true, nameof(Identity), nameof(IdToken), nameof(IdTokenSigningKey), nameof(BeganAt))]
        public bool Success => FailureReason == null && ProviderRefusal == null;

        /// <summary>
        /// Why the flow itself refused the completion. Null on success and when <see cref="ProviderRefusal"/> is set.
        /// </summary>
        public OpenIdConnectAuthFailureReason? FailureReason { get; }

        /// <summary>
        /// What the package's own rules refused with, exactly as they gave it. Null on success and when
        /// <see cref="FailureReason"/> is set.
        /// </summary>
        [JsonIgnore]
        public TRefusal? ProviderRefusal { get; }

        /// <summary>
        /// The account the package's rules accepted, exactly as they gave it, populated on success and when the flow's own
        /// rules then refused it (identity, sign-in time, <c>acr</c>, <c>amr</c>, required claims, a flow already
        /// completed), so the package can name the account in its refusal. Null when the package refused, and when the
        /// state, the cookie, the caller binding, the response, the provider, the code or the token failed. Never act on it
        /// unless <see cref="Success"/> is true. Personal data, so it is left out of <see cref="ToString"/> and of JSON
        /// serialization.
        /// </summary>
        [JsonIgnore]
        public TIdentity? Identity { get; }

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

        internal static OpenIdConnectCodeFlowResult<TIdentity, TRefusal> Succeeded(TIdentity identity, string idToken, string idTokenSigningKey, DateTimeOffset beganAt)
        {
            return new OpenIdConnectCodeFlowResult<TIdentity, TRefusal>(null, null, identity, idToken, idTokenSigningKey, beganAt);
        }

        internal static OpenIdConnectCodeFlowResult<TIdentity, TRefusal> RefusedByProvider(TRefusal refusal)
        {
            return new OpenIdConnectCodeFlowResult<TIdentity, TRefusal>(null, refusal, null, null, null, null);
        }

        internal static OpenIdConnectCodeFlowResult<TIdentity, TRefusal> Refused(OpenIdConnectAuthFailureReason reason, TIdentity identity)
        {
            return new OpenIdConnectCodeFlowResult<TIdentity, TRefusal>(reason, null, identity, null, null, null);
        }

        internal static OpenIdConnectCodeFlowResult<TIdentity, TRefusal> Failed(OpenIdConnectAuthFailureReason reason)
        {
            return new OpenIdConnectCodeFlowResult<TIdentity, TRefusal>(reason, null, null, null, null, null);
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
