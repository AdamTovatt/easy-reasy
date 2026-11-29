namespace EasyReasy.Auth.OpenIdConnect
{
    /// <summary>
    /// How far a provider's clock may be from this server's: the package's one allowance, for an ID token's lifetime and
    /// for a forced login's <c>auth_time</c> against the time its flow began.
    /// </summary>
    internal static class OpenIdConnectClockSkew
    {
        /// <summary>
        /// The allowance, two minutes.
        /// </summary>
        public static readonly TimeSpan Allowance = TimeSpan.FromMinutes(2);
    }
}
