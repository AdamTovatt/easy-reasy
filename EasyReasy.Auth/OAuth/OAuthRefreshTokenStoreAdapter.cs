namespace EasyReasy.Auth
{
    /// <summary>
    /// Presents one grant's refresh tokens for one client in <see cref="IOAuthServerStore"/> as an
    /// <see cref="IRefreshTokenRotationStore"/>, so the token endpoint runs <see cref="RefreshTokenRotation"/>, the
    /// rotation and reuse detection first-party sessions use. One adapter serves one token request.
    /// </summary>
    /// <remarks>
    /// The token endpoint knows the client and grant before it builds the adapter: from the code for a redemption, from
    /// the presented refresh token's row for a refresh. A row of another client or grant reads as not found here, so it
    /// is neither rotated nor taken as reuse.
    /// </remarks>
    internal sealed class OAuthRefreshTokenStoreAdapter : IRefreshTokenRotationStore
    {
        private readonly IOAuthServerStore _store;
        private readonly string _clientId;
        private readonly string _grantId;

        /// <summary>
        /// Initializes the adapter.
        /// </summary>
        /// <param name="store">The application's store.</param>
        /// <param name="clientId">The authenticated client.</param>
        /// <param name="grantId">The grant every row read and stored belongs to.</param>
        public OAuthRefreshTokenStoreAdapter(IOAuthServerStore store, string clientId, string grantId)
        {
            _store = store;
            _clientId = clientId;
            _grantId = grantId;
        }

        /// <inheritdoc />
        public Task StoreAsync(StoredRefreshToken refreshToken, CancellationToken cancellationToken = default)
        {
            return _store.StoreRefreshTokenAsync(OAuthRefreshToken.FromStoredRefreshToken(refreshToken, _clientId, _grantId), cancellationToken);
        }

        /// <inheritdoc />
        public async Task<StoredRefreshToken?> GetByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default)
        {
            OAuthRefreshToken? row = await _store.GetRefreshTokenAsync(tokenHash, cancellationToken);
            if (row == null
                || !string.Equals(row.ClientId, _clientId, StringComparison.Ordinal)
                || !string.Equals(row.GrantId, _grantId, StringComparison.Ordinal))
            {
                return null;
            }

            return row.ToStoredRefreshToken();
        }

        /// <inheritdoc />
        public Task ConsumeSupersededAsync(string familyId, string presentedTokenHash, DateTime consumedAt, CancellationToken cancellationToken = default)
        {
            return _store.ConsumeSupersededRefreshTokensAsync(familyId, presentedTokenHash, consumedAt, cancellationToken);
        }

        /// <inheritdoc />
        public Task InvalidateFamilyAsync(string familyId, CancellationToken cancellationToken = default)
        {
            return _store.InvalidateRefreshTokenFamilyAsync(familyId, cancellationToken);
        }
    }
}
