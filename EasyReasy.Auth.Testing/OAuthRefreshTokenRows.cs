namespace EasyReasy.Auth.Testing
{
    /// <summary>
    /// The refresh tokens of an <see cref="IOAuthServerStore"/>, bound to one client and grant, as the
    /// <see cref="IRefreshTokenRotationStore"/> that <see cref="RefreshTokenContractCheck"/> runs over. It maps only what
    /// the check stores and reads. EasyReasy.Auth's own adapter is internal, and is not opened up for a test package.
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
            OAuthRefreshToken row = new OAuthRefreshToken
            {
                TokenHash = refreshToken.TokenHash,
                FamilyId = refreshToken.FamilyId,
                ReplacesTokenHash = refreshToken.ReplacesTokenHash,
                GrantId = _grantId,
                ClientId = _clientId,
                Subject = refreshToken.Subject,
                AuthType = refreshToken.AuthType,
                CreatedAt = refreshToken.CreatedAt,
                ExpiresAt = refreshToken.ExpiresAt,
            };
            return _store.StoreRefreshTokenAsync(row, cancellationToken);
        }

        /// <inheritdoc />
        public async Task<StoredRefreshToken?> GetByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default)
        {
            OAuthRefreshToken? row = await _store.GetRefreshTokenAsync(tokenHash, cancellationToken);
            return row == null ? null : new StoredRefreshToken
            {
                TokenHash = row.TokenHash,
                Subject = row.Subject,
                AuthType = row.AuthType,
                FamilyId = row.FamilyId,
                ReplacesTokenHash = row.ReplacesTokenHash,
                CreatedAt = row.CreatedAt,
                ExpiresAt = row.ExpiresAt,
                ConsumedAt = row.ConsumedAt,
                IsInvalidated = row.IsInvalidated,
            };
        }

        /// <inheritdoc />
        public Task<bool> MarkAsConsumedAsync(string tokenHash, DateTime consumedAt, CancellationToken cancellationToken = default)
        {
            return _store.ConsumeRefreshTokenAsync(tokenHash, consumedAt, cancellationToken);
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
