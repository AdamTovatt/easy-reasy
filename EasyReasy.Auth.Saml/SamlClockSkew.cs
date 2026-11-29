namespace EasyReasy.Auth.Saml
{
    /// <summary>
    /// How far an identity provider's clock may be from this server's: the package's one allowance, for an assertion's
    /// times and for a forced authentication's <c>AuthnInstant</c> against the time its sign-in began.
    /// </summary>
    internal static class SamlClockSkew
    {
        /// <summary>
        /// The allowance, two minutes.
        /// </summary>
        public static readonly TimeSpan Allowance = TimeSpan.FromMinutes(2);
    }
}
