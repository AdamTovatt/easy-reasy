namespace EasyReasy.Auth.Tests
{
    /// <summary>
    /// In-memory implementation of <see cref="IRefreshTokenStore"/> for testing purposes. A lookup returns a copy, as a
    /// database does, so a caller that must read a token again cannot see a change through the row it already holds.
    /// </summary>
    public class FakeRefreshTokenStore : IRefreshTokenStore
    {
        private readonly Dictionary<string, StoredRefreshToken> _tokens = new Dictionary<string, StoredRefreshToken>();
        private readonly List<string> _invalidatedFamilyIds = new List<string>();

        public Task StoreAsync(StoredRefreshToken refreshToken, CancellationToken cancellationToken = default)
        {
            _tokens[refreshToken.TokenHash] = refreshToken;
            return Task.CompletedTask;
        }

        public Task<StoredRefreshToken?> GetByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(_tokens.TryGetValue(tokenHash, out StoredRefreshToken? token) ? Copy(token) : null);
        }

        public Task<bool> MarkAsConsumedAsync(string tokenHash, DateTime consumedAt, CancellationToken cancellationToken = default)
        {
            if (_tokens.TryGetValue(tokenHash, out StoredRefreshToken? token))
            {
                if (token.ConsumedAt != null)
                {
                    return Task.FromResult(false);
                }

                token.ConsumedAt = consumedAt;
                return Task.FromResult(true);
            }
            return Task.FromResult(false);
        }

        public Task ConsumeSupersededAsync(string familyId, string presentedTokenHash, DateTime consumedAt, CancellationToken cancellationToken = default)
        {
            foreach (StoredRefreshToken token in _tokens.Values)
            {
                if (token.FamilyId == familyId
                    && token.ConsumedAt == null
                    && token.TokenHash != presentedTokenHash
                    && token.ReplacesTokenHash != presentedTokenHash)
                {
                    token.ConsumedAt = consumedAt;
                }
            }
            return Task.CompletedTask;
        }

        public Task InvalidateFamilyAsync(string familyId, CancellationToken cancellationToken = default)
        {
            _invalidatedFamilyIds.Add(familyId);
            foreach (StoredRefreshToken token in _tokens.Values)
            {
                if (token.FamilyId == familyId)
                {
                    token.IsInvalidated = true;
                }
            }
            return Task.CompletedTask;
        }

        public Task<int> InvalidateAllFamiliesForUserAsync(string subject, CancellationToken cancellationToken = default)
        {
            HashSet<string> invalidatedFamilies = new HashSet<string>();
            foreach (StoredRefreshToken token in _tokens.Values)
            {
                if (token.Subject == subject && !token.IsInvalidated)
                {
                    token.IsInvalidated = true;
                    invalidatedFamilies.Add(token.FamilyId);
                }
            }
            return Task.FromResult(invalidatedFamilies.Count);
        }

        /// <summary>
        /// Gets all stored tokens for test inspection.
        /// </summary>
        public IReadOnlyDictionary<string, StoredRefreshToken> Tokens => _tokens;

        /// <summary>
        /// Records every family id passed to <see cref="InvalidateFamilyAsync"/>, in call order, so tests can
        /// assert exactly which families were retired and how many times.
        /// </summary>
        public IReadOnlyList<string> InvalidatedFamilyIds => _invalidatedFamilyIds;

        private static StoredRefreshToken Copy(StoredRefreshToken token)
        {
            return new StoredRefreshToken
            {
                TokenHash = token.TokenHash,
                Subject = token.Subject,
                AuthType = token.AuthType,
                FamilyId = token.FamilyId,
                ReplacesTokenHash = token.ReplacesTokenHash,
                CreatedAt = token.CreatedAt,
                ExpiresAt = token.ExpiresAt,
                ConsumedAt = token.ConsumedAt,
                IsInvalidated = token.IsInvalidated,
                SerializedClaims = token.SerializedClaims,
                SerializedRoles = token.SerializedRoles,
            };
        }
    }
}
