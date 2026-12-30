namespace EasyReasy.Auth.Tests
{
    /// <summary>
    /// An <see cref="IRefreshTokenStore"/> in memory with one <see cref="StoreFault"/>, for showing that the store
    /// contract check finds it.
    /// </summary>
    internal sealed class FaultyRefreshTokenStore : IRefreshTokenStore
    {
        private readonly Dictionary<string, StoredRefreshToken> _tokens = new Dictionary<string, StoredRefreshToken>();
        private readonly StoreFault _fault;

        public FaultyRefreshTokenStore(StoreFault fault)
        {
            _fault = fault;
        }

        public Task StoreAsync(StoredRefreshToken refreshToken, CancellationToken cancellationToken = default)
        {
            _tokens.Add(refreshToken.TokenHash, new StoredRefreshToken
            {
                TokenHash = refreshToken.TokenHash,
                Subject = refreshToken.Subject,
                AuthType = refreshToken.AuthType,
                FamilyId = refreshToken.FamilyId,
                ReplacesTokenHash = _fault == StoreFault.DropsLink ? null : refreshToken.ReplacesTokenHash,
                CreatedAt = refreshToken.CreatedAt,
                ExpiresAt = refreshToken.ExpiresAt,
            });
            return Task.CompletedTask;
        }

        public Task<StoredRefreshToken?> GetByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(_tokens.GetValueOrDefault(tokenHash));
        }

        public Task ConsumeSupersededAsync(string familyId, string presentedTokenHash, DateTime consumedAt, CancellationToken cancellationToken = default)
        {
            string? replaced = _tokens[presentedTokenHash].ReplacesTokenHash;
            foreach (StoredRefreshToken token in _tokens.Values)
            {
                bool inFamily = token.FamilyId == familyId || _fault == StoreFault.ConsumesOtherFamilies;
                bool unconsumed = token.ConsumedAt == null || _fault == StoreFault.OverwritesConsumedAt;
                bool isPresented = token.TokenHash == presentedTokenHash && _fault != StoreFault.ConsumesPresented;
                bool isSuccessor = token.ReplacesTokenHash == presentedTokenHash && _fault != StoreFault.ConsumesSuccessors;
                bool isSkippedNull = token.ReplacesTokenHash == null && _fault == StoreFault.PlainInequality;
                bool isTooFar = token.TokenHash != replaced && token.ReplacesTokenHash != replaced && _fault == StoreFault.ConsumesOneStepOnly;
                if (inFamily && unconsumed && !isPresented && !isSuccessor && !isSkippedNull && !isTooFar)
                {
                    token.ConsumedAt = _fault == StoreFault.ShiftsConsumedAt ? consumedAt.AddHours(1) : consumedAt;
                }

                if (token.FamilyId == familyId && _fault == StoreFault.ConsumeInvalidates)
                {
                    token.IsInvalidated = true;
                }
            }

            return Task.CompletedTask;
        }

        public Task InvalidateFamilyAsync(string familyId, CancellationToken cancellationToken = default)
        {
            foreach (StoredRefreshToken token in _tokens.Values)
            {
                bool inFamily = token.FamilyId == familyId || _fault == StoreFault.InvalidatesOtherFamilies;
                if (inFamily && (token.ConsumedAt == null || _fault != StoreFault.InvalidationSkipsConsumed))
                {
                    token.IsInvalidated = true;
                }
            }

            return Task.CompletedTask;
        }

        public Task<bool> MarkAsConsumedAsync(string tokenHash, DateTime consumedAt, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<int> InvalidateAllFamiliesForUserAsync(string subject, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
