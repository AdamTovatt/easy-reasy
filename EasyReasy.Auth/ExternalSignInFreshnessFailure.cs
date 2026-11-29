namespace EasyReasy.Auth
{
    /// <summary>
    /// Why <see cref="ExternalSignInFreshness.Check"/> refused when a sign-in's authentication happened. A sign-in package
    /// maps each to a refusal reason of its own.
    /// </summary>
    public enum ExternalSignInFreshnessFailure
    {
        /// <summary>
        /// The authentication time is ahead of this server's clock by more than <see cref="ExternalSignInClockSkew.Allowance"/>:
        /// no authentication that happened, so the token or assertion stating it is malformed. Checked whether or not the
        /// flow has a rule, before the rules.
        /// </summary>
        AheadOfClock,

        /// <summary>
        /// The flow has a <see cref="ExternalSignInFreshness.MaxAge"/>, and the provider stated no authentication time.
        /// </summary>
        MissingForMaxAge,

        /// <summary>
        /// The authentication is older than the flow's <see cref="ExternalSignInFreshness.MaxAge"/>.
        /// </summary>
        Stale,

        /// <summary>
        /// The flow forces authentication, and the provider stated no authentication time, so nothing shows credentials
        /// were entered for it.
        /// </summary>
        MissingForForcedAuthentication,

        /// <summary>
        /// The flow forces authentication, and the authentication is earlier than the flow began, less
        /// <see cref="ExternalSignInClockSkew.Allowance"/>: an earlier session was reused.
        /// </summary>
        BeforeBegin,
    }
}
