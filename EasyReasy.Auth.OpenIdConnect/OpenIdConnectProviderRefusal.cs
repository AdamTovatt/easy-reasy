namespace EasyReasy.Auth.OpenIdConnect
{
    /// <summary>
    /// A provider package's refusal of a validated token, given to <see cref="OpenIdConnectCodeFlow.CompleteAsync"/> by the
    /// package's own rules: what it refuses with, and whether the same flow may be tried again with another account.
    /// </summary>
    /// <typeparam name="TRefusal">What the package refuses with.</typeparam>
    public sealed class OpenIdConnectProviderRefusal<TRefusal>
        where TRefusal : class
    {
        /// <summary>
        /// Creates a refusal.
        /// </summary>
        /// <param name="refusal">What the package refuses with, handed back as
        /// <see cref="OpenIdConnectCodeFlowResult{TProviderRefusal}.ProviderRefusal"/>.</param>
        /// <param name="allowsAnotherAccount">See <see cref="AllowsAnotherAccount"/>.</param>
        /// <exception cref="ArgumentNullException"><paramref name="refusal"/> is null.</exception>
        public OpenIdConnectProviderRefusal(TRefusal refusal, bool allowsAnotherAccount)
        {
            ArgumentNullException.ThrowIfNull(refusal);

            Refusal = refusal;
            AllowsAnotherAccount = allowsAnotherAccount;
        }

        /// <summary>
        /// What the package refuses with.
        /// </summary>
        public TRefusal Refusal { get; }

        /// <summary>
        /// Whether the browser keeps its binding cookie, so the person can complete the same flow with another account.
        /// True only for a genuine account refused for which one it is. False for a token the package cannot read an
        /// account from: it proves no account, so it ends the flow in this browser as any bad token does.
        /// </summary>
        public bool AllowsAnotherAccount { get; }
    }
}
