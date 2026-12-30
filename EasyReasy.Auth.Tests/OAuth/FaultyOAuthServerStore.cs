namespace EasyReasy.Auth.Tests
{
    /// <summary>
    /// An <see cref="IOAuthServerStore"/> whose refresh tokens live in a <see cref="FaultyRefreshTokenStore"/>, so it has
    /// that store's <see cref="StoreFault"/>.
    /// </summary>
    internal sealed class FaultyOAuthServerStore : InterceptingOAuthServerStore
    {
        private const string ClientId = "client-1";
        private const string GrantId = "grant-1";

        private readonly FaultyRefreshTokenStore _refreshTokens;

        public FaultyOAuthServerStore(StoreFault fault)
            : base(new InMemoryOAuthServerStore())
        {
            _refreshTokens = new FaultyRefreshTokenStore(fault);
        }

        public override Task StoreRefreshTokenAsync(OAuthRefreshToken refreshToken, CancellationToken cancellationToken = default)
        {
            return _refreshTokens.StoreAsync(
                new StoredRefreshToken
                {
                    TokenHash = refreshToken.TokenHash,
                    Subject = refreshToken.Subject,
                    AuthType = refreshToken.AuthType,
                    FamilyId = refreshToken.FamilyId,
                    ReplacesTokenHash = refreshToken.ReplacesTokenHash,
                    CreatedAt = refreshToken.CreatedAt,
                    ExpiresAt = refreshToken.ExpiresAt,
                },
                cancellationToken);
        }

        public override async Task<OAuthRefreshToken?> GetRefreshTokenAsync(string tokenHash, CancellationToken cancellationToken = default)
        {
            StoredRefreshToken? token = await _refreshTokens.GetByTokenHashAsync(tokenHash, cancellationToken);
            return token == null ? null : new OAuthRefreshToken
            {
                TokenHash = token.TokenHash,
                FamilyId = token.FamilyId,
                ReplacesTokenHash = token.ReplacesTokenHash,
                GrantId = GrantId,
                ClientId = ClientId,
                Subject = token.Subject,
                AuthType = token.AuthType,
                CreatedAt = token.CreatedAt,
                ExpiresAt = token.ExpiresAt,
                ConsumedAt = token.ConsumedAt,
                IsInvalidated = token.IsInvalidated,
            };
        }

        public override Task ConsumeSupersededRefreshTokensAsync(string familyId, string presentedTokenHash, DateTime consumedAt, CancellationToken cancellationToken = default)
        {
            return _refreshTokens.ConsumeSupersededAsync(familyId, presentedTokenHash, consumedAt, cancellationToken);
        }

        public override Task InvalidateRefreshTokenFamilyAsync(string familyId, CancellationToken cancellationToken = default)
        {
            return _refreshTokens.InvalidateFamilyAsync(familyId, cancellationToken);
        }
    }
}
