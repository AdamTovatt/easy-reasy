namespace EasyReasy.Auth.OpenIdConnect
{
    /// <summary>
    /// What a flow asks of the provider, and what its completion will check: the input to
    /// <see cref="IOpenIdConnectAuthService.BeginAsync"/>.
    /// </summary>
    /// <remarks>
    /// Every value here except <see cref="ProviderKey"/> and <see cref="LoginHint"/> decides what the resulting sign-in
    /// proves, so build it from the application's own rules for the flow, never from what the browser sends.
    /// <para>
    /// A re-check at a sensitive moment is <see cref="ForceAuthentication"/>, which completion verifies from the token's
    /// <c>auth_time</c> against the time Begin ran, and optionally a
    /// <see cref="MaxAuthenticationAge"/>, <see cref="AcceptedAcrValues"/> or <see cref="AcceptedAmrValues"/>. A matching
    /// <c>acr</c> or <c>amr</c> proves what the provider asserts, not that a factor ran for this act: a provider may
    /// report a factor from earlier in its session.
    /// </para>
    /// </remarks>
    public sealed class OpenIdConnectAuthBeginRequest
    {
        /// <summary>
        /// The key of the provider to sign in with, as <see cref="IOpenIdConnectProviderResolver"/> knows it. Sealed in
        /// the <c>state</c>, so completion uses the same provider.
        /// </summary>
        public required string ProviderKey { get; init; }

        /// <summary>
        /// The redirect URI the provider sends the browser back to. Must be one of the provider's
        /// <see cref="OpenIdConnectProvider.RedirectUris"/>; the code is redeemed with this same URI, and completion
        /// refuses a response that arrived anywhere else. Begun through <see cref="IOpenIdConnectAuthService"/>, it must
        /// also have <see cref="ProviderKey"/> as one of its path segments, so a redirect URI copied from another
        /// provider is refused.
        /// </summary>
        public required string RedirectUri { get; init; }

        /// <summary>
        /// An opaque value the application chooses for what this flow is for (for example "user X, signing record Y").
        /// The completing endpoint passes the value it expects to <see cref="IOpenIdConnectAuthService.CompleteAsync"/>,
        /// which refuses a flow begun with another before redeeming its code. It travels inside the encrypted
        /// <c>state</c>, so keep it short.
        /// </summary>
        public required string CallerBinding { get; init; }

        /// <summary>
        /// Whether the person must enter their credentials for this flow, even with a session at the provider. Begin sends
        /// <c>prompt=login</c> and asks for <c>auth_time</c> as an essential claim, and completion refuses a token without
        /// it (<see cref="OpenIdConnectAuthFailureReason.ForcedAuthenticationMissingAuthTime"/>) or with one earlier than
        /// the time Begin ran, less <see cref="OpenIdConnectAuthOptions.ForcedAuthenticationAllowance"/>
        /// (<see cref="OpenIdConnectAuthFailureReason.ForcedAuthenticationBeforeBegin"/>), with or without a
        /// <see cref="MaxAuthenticationAge"/>.
        /// </summary>
        /// <remarks>
        /// That proves, to within the allowance, that the person entered credentials after this flow began, whatever the
        /// browser removed from the authorize URL and whether or not the provider honoured the prompt. It does not by
        /// itself prove a second factor ran. With a <see cref="Prompt"/>, both are sent (<c>login select_account</c>); with
        /// <see cref="OpenIdConnectPrompt.None"/>, Begin throws, since that prompt allows no sign-in.
        /// </remarks>
        public bool ForceAuthentication { get; init; }

        /// <summary>
        /// The <c>prompt</c> to send beside a <see cref="ForceAuthentication"/>, or null to send none.
        /// </summary>
        public OpenIdConnectPrompt? Prompt { get; init; }

        /// <summary>
        /// The nonce to send, or null to have Begin generate a random one. Supply one to tie the sign-in to something of
        /// the application's (for example a hash of the record being signed); it comes back as
        /// <see cref="OpenIdConnectUserInfo.Nonce"/>.
        /// </summary>
        public string? Nonce { get; init; }

        /// <summary>
        /// The <c>login_hint</c> to send (the account's sign-in name), or null. A convenience that fills in the sign-in
        /// form; it proves nothing.
        /// </summary>
        public string? LoginHint { get; init; }

        /// <summary>
        /// The longest time since the person last authenticated at the provider that the flow accepts, or null for no
        /// limit. Begin sends it as <c>max_age</c> in whole seconds (at least one) and asks for <c>auth_time</c> as an
        /// essential claim; completion refuses a token without <c>auth_time</c>
        /// (<see cref="OpenIdConnectAuthFailureReason.MissingAuthTime"/>) or with one older than this
        /// (<see cref="OpenIdConnectAuthFailureReason.StaleAuthTime"/>).
        /// </summary>
        /// <remarks>
        /// The age is the registered <see cref="TimeProvider"/>'s now minus <c>auth_time</c>, with no clock skew
        /// allowance: a server clock ahead of the provider's makes every sign-in look that much older, so keep the clock
        /// synchronized, or allow for its drift in the age chosen. An <c>auth_time</c> up to two minutes ahead of the
        /// server clock counts as no age; one further ahead is refused for any flow, as
        /// <see cref="OpenIdConnectAuthFailureReason.InvalidToken"/>.
        /// </remarks>
        public TimeSpan? MaxAuthenticationAge { get; init; }

        /// <summary>
        /// The <c>acr</c> values the flow accepts, any one of them, or null to accept any. Begin asks for <c>acr</c> as an
        /// essential claim with these values; completion refuses a token without <c>acr</c>
        /// (<see cref="OpenIdConnectAuthFailureReason.MissingAcr"/>) or with another value
        /// (<see cref="OpenIdConnectAuthFailureReason.AcrNotAccepted"/>). Matching is exact.
        /// </summary>
        public IReadOnlyList<string>? AcceptedAcrValues { get; init; }

        /// <summary>
        /// The <c>amr</c> values the flow accepts, any one of them, or null to accept any. Begin asks for <c>amr</c> as an
        /// essential claim; completion refuses a token without <c>amr</c>
        /// (<see cref="OpenIdConnectAuthFailureReason.MissingAmr"/>) or whose <c>amr</c> holds none of these
        /// (<see cref="OpenIdConnectAuthFailureReason.AmrNotAccepted"/>). Matching is exact. When both this and
        /// <see cref="AcceptedAcrValues"/> are set, the token must meet both.
        /// </summary>
        public IReadOnlyList<string>? AcceptedAmrValues { get; init; }

        /// <summary>
        /// Further ID token claims the flow requires, each with the one value it must have, or null for none: for example
        /// Microsoft Entra ID's <c>acrs</c> with an authentication context id. Begin asks for each as an essential claim
        /// with its value; completion refuses a token without the claim
        /// (<see cref="OpenIdConnectAuthFailureReason.MissingRequiredClaim"/>) or whose claim neither equals the value nor,
        /// as an array, holds it (<see cref="OpenIdConnectAuthFailureReason.RequiredClaimMismatch"/>). Matching is exact.
        /// Names must not be blank or one of <c>auth_time</c>, <c>acr</c> and <c>amr</c>, which the rules above ask for;
        /// values must not be blank.
        /// </summary>
        public IReadOnlyDictionary<string, string>? RequiredClaimValues { get; init; }

        /// <summary>
        /// The account the person must sign in as, or null for anyone: for a re-check of a signed-in user, their linked
        /// identity. Its issuer must be one the provider can issue as (the provider's issuer, or for an
        /// <see cref="OpenIdConnectIssuer.TenantTemplate"/> the issuer of one tenant); Begin throws otherwise, since no
        /// sign-in could pass. Completion refuses any other account, issuer and subject compared together, as
        /// <see cref="OpenIdConnectAuthFailureReason.IdentityMismatch"/>.
        /// </summary>
        public OpenIdConnectIdentity? ExpectedIdentity { get; init; }
    }
}
