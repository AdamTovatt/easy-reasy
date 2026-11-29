namespace EasyReasy.Auth
{
    /// <summary>
    /// How far an identity provider's clock may be from this server's: the one allowance every sign-in package gives the
    /// times a provider signs, for an ID token's or assertion's own lifetime, an authentication time ahead of the clock,
    /// and a forced authentication against the time its flow began (<see cref="ExternalSignInFreshness"/>).
    /// </summary>
    public static class ExternalSignInClockSkew
    {
        /// <summary>
        /// The allowance, two minutes.
        /// </summary>
        public static readonly TimeSpan Allowance = TimeSpan.FromMinutes(2);
    }
}
