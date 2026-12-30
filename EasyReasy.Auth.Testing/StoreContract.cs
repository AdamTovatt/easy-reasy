namespace EasyReasy.Auth.Testing
{
    /// <summary>
    /// Checks an application's real refresh token store against the contract EasyReasy.Auth's rotation relies on. A store
    /// that gets it wrong still passes every ordinary sign-in and refresh, and shows it only when a stolen token goes
    /// undetected or a session ends for no reason, so run the check in an integration test over the real database.
    /// </summary>
    /// <remarks>
    /// It covers the link from a token to the one it replaced, which tokens
    /// <see cref="IRefreshTokenRotationStore.ConsumeSupersededAsync"/> (or
    /// <see cref="IOAuthServerStore.ConsumeSupersededRefreshTokensAsync"/>) consumes and leaves alone, and family
    /// invalidation reaching consumed rows. It cannot show that a write is atomic. It works in new families of its own
    /// and deletes nothing, so its rows stay behind in the database. They expire after a day.
    /// </remarks>
    public static class StoreContract
    {
        /// <summary>
        /// Checks an <see cref="IRefreshTokenStore"/>.
        /// </summary>
        /// <param name="store">The application's store.</param>
        /// <param name="subject">The subject to store tokens for: one that exists, if the store's table refers to it.</param>
        /// <param name="cancellationToken">A token to cancel the operation.</param>
        /// <exception cref="StoreContractException">The store breaks the contract; the message lists how.</exception>
        public static Task CheckRefreshTokenStoreAsync(IRefreshTokenStore store, string subject, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(store);
            ArgumentException.ThrowIfNullOrWhiteSpace(subject);

            return new RefreshTokenContractCheck(store, subject, cancellationToken).RunAsync();
        }

        /// <summary>
        /// Checks the refresh tokens of an <see cref="IOAuthServerStore"/>. The client, grant and subject must belong
        /// together and exist, if the store's tables refer to them.
        /// </summary>
        /// <param name="store">The application's store.</param>
        /// <param name="clientId">The client to bind the tokens to.</param>
        /// <param name="grantId">The grant to store the tokens under.</param>
        /// <param name="subject">The subject to store the tokens for.</param>
        /// <param name="cancellationToken">A token to cancel the operation.</param>
        /// <exception cref="StoreContractException">The store breaks the contract; the message lists how.</exception>
        public static Task CheckOAuthServerStoreAsync(IOAuthServerStore store, string clientId, string grantId, string subject, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(store);
            ArgumentException.ThrowIfNullOrWhiteSpace(clientId);
            ArgumentException.ThrowIfNullOrWhiteSpace(grantId);
            ArgumentException.ThrowIfNullOrWhiteSpace(subject);

            return new RefreshTokenContractCheck(new OAuthRefreshTokenRows(store, clientId, grantId), subject, cancellationToken).RunAsync();
        }
    }
}
