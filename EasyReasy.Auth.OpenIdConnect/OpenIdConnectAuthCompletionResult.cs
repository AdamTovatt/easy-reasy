using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;

namespace EasyReasy.Auth.OpenIdConnect
{
    /// <summary>
    /// The outcome of <see cref="IOpenIdConnectAuthService.CompleteAsync"/>: the validated identity and the ID token it
    /// was read from, or the reason the flow was refused.
    /// </summary>
    /// <remarks>
    /// An application that keeps its own audit of each sign-in writes it from this result, with the caller binding it
    /// passed to <see cref="IOpenIdConnectAuthService.CompleteAsync"/>: the account and, in <see cref="UserInfo"/>,
    /// <c>auth_time</c>, <c>acr</c> and <c>amr</c>, with any required claims in its
    /// <see cref="OpenIdConnectUserInfo.Claims"/>.
    /// </remarks>
    public sealed class OpenIdConnectAuthCompletionResult
    {
        private OpenIdConnectAuthCompletionResult(
            OpenIdConnectUserInfo? userInfo,
            string? idToken,
            string? idTokenSigningKey,
            DateTimeOffset? beganAt,
            OpenIdConnectAuthFailureReason? failureReason,
            OpenIdConnectIdentity? attemptedIdentity)
        {
            UserInfo = userInfo;
            IdToken = idToken;
            IdTokenSigningKey = idTokenSigningKey;
            BeganAt = beganAt;
            FailureReason = failureReason;
            AttemptedIdentity = attemptedIdentity;
        }

        /// <summary>
        /// Whether every check passed.
        /// </summary>
        [MemberNotNullWhen(true, nameof(UserInfo), nameof(IdToken), nameof(IdTokenSigningKey), nameof(BeganAt), nameof(AttemptedIdentity))]
        [MemberNotNullWhen(false, nameof(FailureReason))]
        public bool Success => FailureReason == null;

        /// <summary>
        /// The validated identity. Only populated when <see cref="Success"/> is true. Personal data, so it is left out of
        /// <see cref="ToString"/> and of JSON serialization.
        /// </summary>
        [JsonIgnore]
        public OpenIdConnectUserInfo? UserInfo { get; }

        /// <summary>
        /// The raw ID token <see cref="UserInfo"/> was read from, exactly as the provider's token endpoint returned it and
        /// after every check passed. Only populated when <see cref="Success"/> is true.
        /// </summary>
        /// <remarks>
        /// Evidence for a record signed through a re-check: the provider's own signature over the account, the sign-in
        /// time, <c>acr</c>, <c>amr</c> and the nonce. Seal it with the record it vouches for (encrypted, with access to
        /// it audited); never log it or send it to a browser. It is a bearer credential for this client id until it
        /// expires. <see cref="ToString"/> shows it as <c>[REDACTED]</c>, JSON serialization leaves it out, and the
        /// sign-in endpoints never pass it on. To check it later, seal <see cref="IdTokenSigningKey"/> with it, since
        /// providers rotate and retire keys.
        /// </remarks>
        [JsonIgnore]
        public string? IdToken { get; }

        /// <summary>
        /// The provider's public key <see cref="IdToken"/>'s signature verified with, as a JSON Web Key (its <c>kty</c>,
        /// <c>kid</c> and public members, never a private one). Only populated when <see cref="Success"/> is true.
        /// </summary>
        /// <remarks>
        /// Keep it with the sealed ID token: the provider drops a key from its key set once it rotates it out, and this is
        /// what lets the token's signature be checked after that. Public, so not a secret; left out of JSON serialization
        /// only because it belongs with the token.
        /// </remarks>
        [JsonIgnore]
        public string? IdTokenSigningKey { get; }

        /// <summary>
        /// When the flow's Begin ran, in whole seconds, as this server sealed it in the <c>state</c>. Only populated when
        /// <see cref="Success"/> is true.
        /// </summary>
        /// <remarks>
        /// Evidence beside <see cref="IdToken"/>: a flow begun with
        /// <see cref="OpenIdConnectAuthBeginRequest.ForceAuthentication"/> was checked to have the token's <c>auth_time</c>
        /// no earlier than this, less <see cref="OpenIdConnectAuthOptions.ForcedAuthenticationAllowance"/>. The token does
        /// not carry this time, so seal it with the token and the record to show what the check compared. It is this server's word,
        /// not the provider's: the provider signs the <c>auth_time</c>, never this time.
        /// </remarks>
        public DateTimeOffset? BeganAt { get; }

        /// <summary>
        /// Why the flow was refused. Only populated when <see cref="Success"/> is false.
        /// </summary>
        public OpenIdConnectAuthFailureReason? FailureReason { get; }

        /// <summary>
        /// The account, for an audit record: populated on success, and on a refusal of a genuine token (its identity,
        /// sign-in time, <c>acr</c>, <c>amr</c> or required claims, or a flow already completed). Null when the state, the cookie, the caller binding, the response, the
        /// provider, the code or the token failed, because no trustworthy account is known then.
        /// </summary>
        public OpenIdConnectIdentity? AttemptedIdentity { get; }

        internal static OpenIdConnectAuthCompletionResult Succeeded(OpenIdConnectUserInfo userInfo, string idToken, string idTokenSigningKey, DateTimeOffset beganAt)
        {
            return new OpenIdConnectAuthCompletionResult(userInfo, idToken, idTokenSigningKey, beganAt, null, userInfo.Identity);
        }

        internal static OpenIdConnectAuthCompletionResult Refused(OpenIdConnectAuthFailureReason reason, OpenIdConnectIdentity attemptedIdentity)
        {
            return new OpenIdConnectAuthCompletionResult(null, null, null, null, reason, attemptedIdentity);
        }

        internal static OpenIdConnectAuthCompletionResult Failed(OpenIdConnectAuthFailureReason reason)
        {
            return new OpenIdConnectAuthCompletionResult(null, null, null, null, reason, null);
        }

        /// <summary>
        /// The application-facing form of the shared flow's outcome: the identity only on success, the account alone on a
        /// refusal of a genuine token. The application's flow has no provider rules, so a refusal is always the flow's.
        /// </summary>
        internal static OpenIdConnectAuthCompletionResult From(OpenIdConnectCodeFlowResult<OpenIdConnectUserInfo, OpenIdConnectAuthCompletionResult> result)
        {
            if (result.Success)
            {
                return Succeeded(result.Identity, result.IdToken, result.IdTokenSigningKey, result.BeganAt.Value);
            }

            OpenIdConnectAuthFailureReason reason = result.FailureReason
                ?? throw new UnreachableException("A flow without provider rules is refused with a reason of its own.");
            return result.Identity != null ? Refused(reason, result.Identity.Identity) : Failed(reason);
        }

        /// <summary>
        /// Describes the outcome without the identity's details, and with the ID token as <c>[REDACTED]</c>, so the result
        /// is safe to log. JSON serialization leaves out the same, and the signing key.
        /// </summary>
        /// <returns>The outcome, the failure reason and the account when they are known.</returns>
        public override string ToString()
        {
            List<string> parts = new List<string> { $"{nameof(Success)} = {(Success ? "true" : "false")}" };

            if (FailureReason is OpenIdConnectAuthFailureReason reason)
            {
                parts.Add($"{nameof(FailureReason)} = {reason}");
            }

            if (AttemptedIdentity is OpenIdConnectIdentity identity)
            {
                parts.Add($"{nameof(AttemptedIdentity)} = {identity}");
            }

            if (IdToken != null)
            {
                parts.Add($"{nameof(IdToken)} = [REDACTED]");
            }

            return $"{nameof(OpenIdConnectAuthCompletionResult)} {{ {string.Join(", ", parts)} }}";
        }
    }
}
