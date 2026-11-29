namespace EasyReasy.Auth
{
    /// <summary>
    /// The rule for when a browser-redirect sign-in's authentication happened, as its flow was begun with: how old it may
    /// be, and whether credentials must have been entered after the flow began. Completion checks the time the provider
    /// signed (an OpenID Connect <c>auth_time</c>, a SAML <c>AuthnInstant</c>) first with <see cref="IsAheadOfClock"/>,
    /// whatever the flow's rule, then with <see cref="Check"/>: the one home of both checks for every sign-in package,
    /// with <see cref="ExternalSignInClockSkew.Allowance"/>.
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
        /// Whether the authentication time the provider stated is ahead of the clock by more than
        /// <see cref="ExternalSignInClockSkew.Allowance"/>: no authentication that happened, so the token or assertion
        /// stating it is malformed. Checked for every sign-in, whether or not its flow has a rule, and before
        /// <see cref="Check"/>, which would count such a time as no age against a max age. Within the allowance it is the
        /// clocks' drift.
        /// </summary>
        /// <param name="authenticatedAt">The authentication time, or null when the provider stated none, which is never
        /// ahead.</param>
        /// <param name="clock">The clock completion runs on.</param>
        /// <returns>Whether the time is ahead of the clock.</returns>
        public static bool IsAheadOfClock(DateTimeOffset? authenticatedAt, TimeProvider clock)
        {
            ArgumentNullException.ThrowIfNull(clock);
            return IsAheadOf(authenticatedAt, clock.GetUtcNow());
        }

        /// <summary>
        /// Checks the authentication time the provider stated against the flow's rule, the first broken one reported: the
        /// max age, then a forced authentication. The time must have passed <see cref="IsAheadOfClock"/> first: one ahead
        /// of the clock throws, so a caller that skips that check fails closed rather than counting it as no age.
        /// </summary>
        /// <param name="authenticatedAt">The authentication time, or null when the provider stated none.</param>
        /// <param name="clock">The clock completion runs on.</param>
        /// <returns>Null when the time meets the rule, otherwise why it does not.</returns>
        /// <remarks>
        /// Two checks rather than one result, as they run at different points: a time ahead of the clock is a malformed
        /// token or assertion, refused before the flow's other rules with no account, while freshness is reported after
        /// them. One result holding both would have each package split it apart again.
        /// </remarks>
        /// <exception cref="ArgumentException"><paramref name="authenticatedAt"/> is ahead of the clock, as
        /// <see cref="IsAheadOfClock"/> reports.</exception>
        public ExternalSignInFreshnessFailure? Check(DateTimeOffset? authenticatedAt, TimeProvider clock)
        {
            ArgumentNullException.ThrowIfNull(clock);
            DateTimeOffset now = clock.GetUtcNow();

            if (IsAheadOf(authenticatedAt, now))
            {
                throw new ArgumentException(
                    $"The authentication time {authenticatedAt:O} is ahead of the clock by more than the allowed skew; refuse it as malformed after {nameof(IsAheadOfClock)}, before {nameof(Check)}.",
                    nameof(authenticatedAt));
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

        private static bool IsAheadOf(DateTimeOffset? authenticatedAt, DateTimeOffset now)
        {
            return authenticatedAt > now + ExternalSignInClockSkew.Allowance;
        }
    }
}
