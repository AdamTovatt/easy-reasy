namespace EasyReasy.Auth.Testing
{
    /// <summary>
    /// The checks behind <see cref="StoreContract"/>, written once over
    /// <see cref="IRefreshTokenRotationStore"/>. One instance serves one run.
    /// </summary>
    internal sealed class RefreshTokenContractCheck
    {
        private readonly IRefreshTokenRotationStore _rows;
        private readonly string _subject;
        private readonly CancellationToken _cancellationToken;
        private readonly DateTime _now = WholeSecondsUtcNow();
        private readonly List<string> _failures = new List<string>();

        public RefreshTokenContractCheck(IRefreshTokenRotationStore rows, string subject, CancellationToken cancellationToken)
        {
            _rows = rows;
            _subject = subject;
            _cancellationToken = cancellationToken;
        }

        /// <summary>
        /// Runs every check, then throws if any rule was broken.
        /// </summary>
        /// <exception cref="StoreContractException">The store breaks the contract.</exception>
        public async Task RunAsync()
        {
            await CheckLinkRoundTripAsync();
            await CheckFirstTokenPresentedAsync();
            await CheckSuccessorPresentedAsync();
            await CheckFamilyInvalidationAsync();

            if (_failures.Count > 0)
            {
                throw new StoreContractException(_failures);
            }
        }

        private async Task CheckLinkRoundTripAsync()
        {
            string family = NewFamily();
            string first = await StoreAsync(family, null);
            string successor = await StoreAsync(family, first);

            Expect((await ReadAsync(first)).ReplacesTokenHash == null, "A family's first token must read back with a null ReplacesTokenHash.");
            Expect((await ReadAsync(successor)).ReplacesTokenHash == first, "A token's ReplacesTokenHash must read back as it was stored.");
        }

        private async Task CheckFirstTokenPresentedAsync()
        {
            string family = NewFamily();
            string first = await StoreAsync(family, null);
            string successor = await StoreAsync(family, first);
            string sibling = await StoreAsync(family, first);

            await _rows.ConsumeSupersededAsync(family, first, _now, _cancellationToken);

            await ExpectLiveAsync(first, "Consuming what a family's first token superseded must leave that token unconsumed.");
            await ExpectLiveAsync(successor, "Consuming what a family's first token superseded must leave its successors unconsumed.");
            await ExpectLiveAsync(sibling, "Consuming what a family's first token superseded must leave every one of its successors unconsumed, not only the first.");
        }

        private async Task CheckSuccessorPresentedAsync()
        {
            string otherFamily = NewFamily();
            string otherFirst = await StoreAsync(otherFamily, null);
            string otherSuccessor = await StoreAsync(otherFamily, otherFirst);

            string family = NewFamily();
            string first = await StoreAsync(family, null);
            string presented = await StoreAsync(family, first);
            string sibling = await StoreAsync(family, first);
            string siblingSuccessor = await StoreAsync(family, sibling);
            string successor = await StoreAsync(family, presented);

            await _rows.ConsumeSupersededAsync(family, presented, _now, _cancellationToken);

            // The time is taken out of the row: a store may hand back the row it holds, which the repeat would change.
            DateTime? firstConsumedAt = (await ReadAsync(first)).ConsumedAt;
            Expect(firstConsumedAt != null, "Presenting a token must consume the family's first token, whose ReplacesTokenHash is null. In SQL the exclusion must be null-safe: replaces_token_hash IS DISTINCT FROM @presented, not <>.");
            Expect(firstConsumedAt == null || firstConsumedAt == _now, "A consumed token's ConsumedAt must read back as the UTC time the call was given.");
            Expect((await ReadAsync(sibling)).ConsumedAt != null, "Presenting a token must consume the other tokens issued in exchange for the same one.");
            Expect((await ReadAsync(siblingSuccessor)).ConsumedAt != null, "Presenting a token must consume the tokens issued in exchange for its siblings: every other token of the family, not only those one step away.");
            await ExpectLiveAsync(presented, "The presented token must stay unconsumed.");
            await ExpectLiveAsync(successor, "A token issued in exchange for the presented one must stay unconsumed. Its ReplacesTokenHash is what excludes it.");
            await ExpectLiveAsync(otherFirst, "Another family's first token must stay unconsumed.");
            await ExpectLiveAsync(otherSuccessor, "Another family's tokens must stay unconsumed.");

            await _rows.ConsumeSupersededAsync(family, presented, _now.AddMinutes(1), _cancellationToken);

            Expect((await ReadAsync(first)).ConsumedAt == firstConsumedAt, "Repeating the call must leave the ConsumedAt of a token already consumed as it was.");
            await ExpectLiveAsync(presented, "Repeating the call must leave the presented token unconsumed.");
            await ExpectLiveAsync(successor, "Repeating the call must leave the presented token's successors unconsumed.");
        }

        private async Task CheckFamilyInvalidationAsync()
        {
            string otherFamily = NewFamily();
            string other = await StoreAsync(otherFamily, null);

            string family = NewFamily();
            string consumed = await StoreAsync(family, null);
            string live = await StoreAsync(family, consumed);
            await _rows.ConsumeSupersededAsync(family, live, _now, _cancellationToken);

            await _rows.InvalidateFamilyAsync(family, _cancellationToken);

            Expect((await ReadAsync(consumed)).IsInvalidated, "Invalidating a family must reach its consumed tokens too.");
            Expect((await ReadAsync(live)).IsInvalidated, "Invalidating a family must reach its unconsumed tokens.");
            Expect(!(await ReadAsync(other)).IsInvalidated, "Invalidating a family must leave another family alone.");
        }

        /// <summary>
        /// The time to the second, which every database keeps exactly, so a time read back can be compared.
        /// </summary>
        private static DateTime WholeSecondsUtcNow()
        {
            DateTime now = DateTime.UtcNow;
            return now.AddTicks(-(now.Ticks % TimeSpan.TicksPerSecond));
        }

        private static string NewFamily()
        {
            return Guid.NewGuid().ToString();
        }

        private async Task<string> StoreAsync(string familyId, string? replacesTokenHash)
        {
            StoredRefreshToken token = new StoredRefreshToken
            {
                TokenHash = SecureToken.Hash(SecureToken.Generate()),
                Subject = _subject,
                AuthType = "user",
                FamilyId = familyId,
                ReplacesTokenHash = replacesTokenHash,
                CreatedAt = _now,
                ExpiresAt = _now.AddDays(1),
            };
            await _rows.StoreAsync(token, _cancellationToken);
            return token.TokenHash;
        }

        private async Task<StoredRefreshToken> ReadAsync(string tokenHash)
        {
            // Nothing else can be judged without the row, so this ends the run with what was found so far.
            return await _rows.GetByTokenHashAsync(tokenHash, _cancellationToken)
                ?? throw new StoreContractException([.. _failures, "A stored token must be found by its hash until it expires."]);
        }

        private async Task ExpectLiveAsync(string tokenHash, string rule)
        {
            StoredRefreshToken token = await ReadAsync(tokenHash);
            Expect(token.ConsumedAt == null, rule);
            Expect(!token.IsInvalidated, "Consuming what a token superseded must not invalidate any token.");
        }

        private void Expect(bool holds, string rule)
        {
            if (!holds && !_failures.Contains(rule))
            {
                _failures.Add(rule);
            }
        }
    }
}
