namespace EasyReasy.Auth.OpenIdConnect
{
    /// <summary>
    /// The OpenID Connect <c>prompt</c> sent to the provider, which decides what the person is asked to do at sign-in.
    /// Whether a provider honours each value is the provider's property, so check its documentation.
    /// </summary>
    /// <remarks>
    /// <c>prompt=login</c> is not a member: a request's <c>ForceAuthentication</c> sends it, and completion verifies it,
    /// so it is never sent unchecked.
    /// </remarks>
    public enum OpenIdConnectPrompt
    {
        /// <summary>
        /// <c>prompt=none</c>: no interaction. The provider answers with an error instead of a code when the person would
        /// have to do anything.
        /// </summary>
        None,

        /// <summary>
        /// <c>prompt=consent</c>: the consent dialog is shown after sign-in.
        /// </summary>
        Consent,

        /// <summary>
        /// <c>prompt=select_account</c>: the account picker is shown, even with one session at the provider.
        /// </summary>
        SelectAccount,
    }
}
