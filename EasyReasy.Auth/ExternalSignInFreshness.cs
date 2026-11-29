namespace EasyReasy.Auth
{
    /// <summary>
    /// The rule for when a browser-redirect sign-in's authentication happened, as its flow was begun with: how old it may
    /// be, and whether credentials must have been entered after the flow began. Completion checks the time the provider
    /// signed (an OpenID Connect <c>auth_time</c>, a SAML <c>AuthnInstant</c>) with <see cref="Check"/>, the one home of
    /// this rule for every sign-in package, with <see cref="ExternalSignInClockSkew.Allowance"/>.
    /// </summary>
    /// <remarks>
    /// A request to re-authenticate (<c>prompt=login</c>, <c>ForceAuthn</c>) travels in the browser's address bar, where it
    /// can be removed, and a provider may not honour it. Only the signed authentication time shows the person signed in
    /// for this flow, so a flow that forces authentication is checked against the time it began, which its sealed state
    /// carries.
    /// </remarks>
    public sealed class ExternalSignInFreshness
    {
        /// <summary>
        /// When the flow began, from its sealed state.
        /// </summary>
        public required DateTimeOffset BeganAt { get; init; }

        /// <summary>
        /// Whether the flow forces authentication: the authentication must be no earlier than <see cref="BeganAt"/>, less
        /// <see cref="ExternalSignInClockSkew.Allowance"/>.
        /// </summary>
        public required bool ForcesAuthentication { get; init; }

        /// <summary>
        /// How old the authentication may be at completion, or null for no limit.
        /// </summary>
        public required TimeSpan? MaxAge { get; init; }

        /// <summary>
        /// Checks the authentication time the provider stated, the first broken rule reported: ahead of the clock, then
        /// the max age, then a forced authentication.
        /// </summary>
        /// <param name="authenticatedAt">The authentication time, or null when the provider stated none.</param>
        /// <param name="clock">The clock completion runs on.</param>
        /// <returns>Null when the time meets the rule, otherwise why it does not.</returns>
        public ExternalSignInFreshnessFailure? Check(DateTimeOffset? authenticatedAt, TimeProvider clock)
        {
            ArgumentNullException.ThrowIfNull(clock);
            DateTimeOffset now = clock.GetUtcNow();

            // Ahead of the clock it would count as no age against a max age; within the skew it is the clocks' drift.
            if (authenticatedAt > now + ExternalSignInClockSkew.Allowance)
            {
                return ExternalSignInFreshnessFailure.AheadOfClock;
            }

            if (MaxAge is TimeSpan maxAge)
            {
                if (authenticatedAt is not DateTimeOffset authenticatedForMaxAge)
                {
                    return ExternalSignInFreshnessFailure.MissingForMaxAge;
                }

                if (now - authenticatedForMaxAge > maxAge)
                {
                    return ExternalSignInFreshnessFailure.Stale;
                }
            }

            if (ForcesAuthentication)
            {
                if (authenticatedAt is not DateTimeOffset authenticatedForForce)
                {
                    return ExternalSignInFreshnessFailure.MissingForForcedAuthentication;
                }

                if (authenticatedForForce < BeganAt - ExternalSignInClockSkew.Allowance)
                {
                    return ExternalSignInFreshnessFailure.BeforeBegin;
                }
            }

            return null;
        }
    }
}
