namespace EasyReasy.Auth.Testing
{
    /// <summary>
    /// The refresh tokens of an <see cref="IOAuthServerStore"/>, bound to one client and grant, as the
    /// <see cref="IRefreshTokenRotationStore"/> that <see cref="RefreshTokenContractCheck"/> runs over. Unlike
    /// EasyReasy.Auth's own adapter, it does not treat a row of another client or grant as not found.
    /// </summary>
    internal sealed class OAuthRefreshTokenRows : IRefreshTokenRotationStore
    {
        private readonly IOAuthServerStore _store;
        private readonly string _clientId;
        private readonly string _grantId;

        public OAuthRefreshTokenRows(IOAuthServerStore store, string clientId, string grantId)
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
            return row?.ToStoredRefreshToken();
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
