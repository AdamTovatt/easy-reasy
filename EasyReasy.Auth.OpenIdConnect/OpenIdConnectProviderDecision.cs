using System.Diagnostics.CodeAnalysis;

namespace EasyReasy.Auth.OpenIdConnect
{
    /// <summary>
    /// What a provider package's own rules decide about a validated token, given to
    /// <see cref="OpenIdConnectCodeFlow.CompleteAsync"/>: the account the package read from it, or a refusal and whether the
    /// same flow may be tried again with another account.
    /// </summary>
    /// <typeparam name="TIdentity">The package's own type for an account.</typeparam>
    /// <typeparam name="TRefusal">What the package refuses with.</typeparam>
    public sealed class OpenIdConnectProviderDecision<TIdentity, TRefusal>
        where TIdentity : class
        where TRefusal : class
    {
        private OpenIdConnectProviderDecision(TIdentity? identity, TRefusal? refusal, bool allowsAnotherAccount)
        {
            Identity = identity;
            Refusal = refusal;
            AllowsAnotherAccount = allowsAnotherAccount;
        }

        /// <summary>
        /// Whether the package accepts the account. The flow's own rules still apply to it.
        /// </summary>
        [MemberNotNullWhen(true, nameof(Identity))]
        [MemberNotNullWhen(false, nameof(Refusal))]
        public bool IsAccepted => Identity != null;

        /// <summary>
        /// The account the package read from the token. Null when it refused.
        /// </summary>
        public TIdentity? Identity { get; }

        /// <summary>
        /// What the package refuses with. Null when it accepted.
        /// </summary>
        public TRefusal? Refusal { get; }

        /// <summary>
        /// Whether the browser keeps its binding cookie, so the person can complete the same flow with another account.
        /// Always false when the package accepted: a flow that its own rules then refuse ends in this browser.
        /// </summary>
        public bool AllowsAnotherAccount { get; }

        /// <summary>
        /// Accepts the account, for the flow's own rules to check next.
        /// </summary>
        /// <param name="identity">The account as the package reads it, handed back as
        /// <see cref="OpenIdConnectCodeFlowResult{TIdentity, TRefusal}.Identity"/>.</param>
        /// <returns>The decision.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="identity"/> is null.</exception>
        public static OpenIdConnectProviderDecision<TIdentity, TRefusal> Accept(TIdentity identity)
        {
            ArgumentNullException.ThrowIfNull(identity);

            return new OpenIdConnectProviderDecision<TIdentity, TRefusal>(identity, null, false);
        }

        /// <summary>
        /// Refuses the token.
        /// </summary>
        /// <param name="refusal">What the package refuses with, handed back as
        /// <see cref="OpenIdConnectCodeFlowResult{TIdentity, TRefusal}.ProviderRefusal"/>. It names the account itself where
        /// the package needs that.</param>
        /// <param name="allowsAnotherAccount">Whether the browser keeps its binding cookie, so the person can complete the
        /// same flow with another account. True only for a genuine account refused for which one it is. False for a token
        /// the package cannot read an account from: it proves no account, so it ends the flow in this browser as any bad
        /// token does.</param>
        /// <returns>The decision.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="refusal"/> is null.</exception>
        public static OpenIdConnectProviderDecision<TIdentity, TRefusal> Refuse(TRefusal refusal, bool allowsAnotherAccount)
        {
            ArgumentNullException.ThrowIfNull(refusal);

            return new OpenIdConnectProviderDecision<TIdentity, TRefusal>(null, refusal, allowsAnotherAccount);
        }
    }
}
