namespace EasyReasy.Auth
{
    /// <summary>
    /// How far an identity provider's clock may be from this server's: the one allowance every sign-in package gives the
    /// times a provider signs, for an ID token's or assertion's own lifetime and an authentication time ahead of the
    /// clock. A forced authentication is compared with the time its flow began under a much smaller allowance of its own,
    /// <see cref="ExternalSignInFreshness.ForcedAuthenticationAllowance"/>.
    /// </summary>
    public static class ExternalSignInClockSkew
    {
        /// <summary>
        /// The allowance, two minutes.
        /// </summary>
        public static readonly TimeSpan Allowance = TimeSpan.FromMinutes(2);
    }
}
