namespace EasyReasy.Auth.Tests
{
    /// <summary>
    /// A refresh token stays usable until a token issued in exchange for it is used. So a client whose reply was lost can
    /// present it again, and two holders of one token are found out when the second of them uses what it got.
    /// </summary>
    [TestClass]
    public class RefreshTokenReplacedOnUseTests
    {
        private static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(30);

        private readonly FakeRefreshTokenStore _store = new FakeRefreshTokenStore();
        private readonly FakeTimeProvider _clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        private readonly JwtTokenService _jwtTokenService = new JwtTokenService("super_secret_key_12345_12345_12345", "test-issuer");

        [TestMethod]
        [DataRow(0, DisplayName = "at once")]
        [DataRow(29, DisplayName = "29 days later")]
        public async Task RefreshAsync_SameTokenAfterALostReply_SucceedsAndTheSessionGoesOn(int daysBeforeTheRetry)
        {
            string token = await StartFamilyAsync();
            await RefreshSuccessfullyAsync(token);
            _clock.Advance(TimeSpan.FromDays(daysBeforeTheRetry));

            string retried = await RefreshSuccessfullyAsync(token);
            string next = await RefreshSuccessfullyAsync(retried);

            await RefreshSuccessfullyAsync(next);
            Assert.AreEqual(0, _store.InvalidatedFamilyIds.Count);
        }

        [TestMethod]
        public async Task RefreshAsync_SameTokenAfterSeveralLostReplies_SucceedsEachTime()
        {
            string token = await StartFamilyAsync();
            for (int lostReply = 0; lostReply < 5; lostReply++)
            {
                await RefreshSuccessfullyAsync(token);
            }

            string retried = await RefreshSuccessfullyAsync(token);

            await RefreshSuccessfullyAsync(retried);
        }

        [TestMethod]
        [DataRow(true, DisplayName = "the replaced token")]
        [DataRow(false, DisplayName = "its other successor")]
        public async Task RefreshAsync_ReplacedTokenOrOtherSuccessorAfterOneSuccessorWasUsed_IsTheftAndInvalidatesTheFamily(bool presentReplacedToken)
        {
            string token = await StartFamilyAsync();
            string unused = await RefreshSuccessfullyAsync(token);
            string used = await RefreshSuccessfullyAsync(token);
            string live = await RefreshSuccessfullyAsync(used);

            RefreshResult reuse = await RefreshAsync(presentReplacedToken ? token : unused);

            Assert.AreEqual(RefreshFailureReason.TheftDetected, reuse.FailureReason);
            Assert.IsTrue(_store.Tokens.Values.All(row => row.IsInvalidated));
            Assert.AreEqual(RefreshFailureReason.TokenInvalidated, (await RefreshAsync(live)).FailureReason);
        }

        [TestMethod]
        [DataRow(false, DisplayName = "the shared token's row still stored")]
        [DataRow(true, DisplayName = "the shared token's row expired and deleted")]
        public async Task RefreshAsync_ThiefAndClientSharingAToken_AreBothOutOnceTheSecondSuccessorIsPresented(bool sharedRowDeleted)
        {
            string shared = await StartFamilyAsync();
            _clock.Advance(RefreshTokenLifetime - TimeSpan.FromDays(1));
            string thiefs = await RefreshSuccessfullyAsync(shared);
            string clients = await RefreshSuccessfullyAsync(shared);
            if (sharedRowDeleted)
            {
                _clock.Advance(TimeSpan.FromDays(2));
                _store.DeleteExpired(_clock.GetUtcNow().UtcDateTime);
                Assert.IsFalse(_store.Tokens.ContainsKey(SecureToken.Hash(shared)));
            }

            string thiefsNext = await RefreshSuccessfullyAsync(thiefs);
            RefreshResult client = await RefreshAsync(clients);

            Assert.AreEqual(RefreshFailureReason.TheftDetected, client.FailureReason);
            Assert.AreEqual(RefreshFailureReason.TokenInvalidated, (await RefreshAsync(thiefsNext)).FailureReason);
            Assert.IsTrue(_store.Tokens.Values.All(row => row.IsInvalidated));
        }

        [TestMethod]
        [DataRow(false, DisplayName = "denies")]
        [DataRow(true, DisplayName = "throws")]
        public async Task RefreshAsync_ResolverRefusesAReplacement_WritesNothing(bool throws)
        {
            string token = await StartFamilyAsync();
            await RefreshSuccessfullyAsync(token);
            string replacement = await RefreshSuccessfullyAsync(token);
            FakeRefreshClaimsResolver resolver = new FakeRefreshClaimsResolver(_ => throws
                ? throw new InvalidOperationException("resolver blew up")
                : RefreshClaimsDecision.Deny());
            RefreshTokenService refusing = BuildService(resolver);

            if (throws)
            {
                await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => refusing.RefreshAsync(replacement, _jwtTokenService));
            }
            else
            {
                RefreshResult denied = await refusing.RefreshAsync(replacement, _jwtTokenService);
                Assert.AreEqual(RefreshFailureReason.DeniedByResolver, denied.FailureReason);
            }

            Assert.AreEqual(3, _store.Tokens.Count);
            Assert.IsTrue(_store.Tokens.Values.All(row => row.ConsumedAt == null));
            Assert.IsFalse(_store.Tokens.Values.Any(row => row.IsInvalidated));
            await RefreshSuccessfullyAsync(token);
        }

        [TestMethod]
        public async Task RefreshAsync_UnconsumedRowFromBeforeTheUpgrade_RefreshesAndIsRefusedOnceItsReplacementIsUsed()
        {
            string consumed = await StoreRowFromBeforeTheUpgradeAsync(consumedAt: _clock.GetUtcNow().UtcDateTime.AddDays(-1));
            string current = await StoreRowFromBeforeTheUpgradeAsync(consumedAt: null);
            DateTime? consumedAtBefore = _store.Tokens[SecureToken.Hash(consumed)].ConsumedAt;

            await RefreshSuccessfullyAsync(current);
            string retried = await RefreshSuccessfullyAsync(current);
            await RefreshSuccessfullyAsync(retried);

            Assert.AreEqual(consumedAtBefore, _store.Tokens[SecureToken.Hash(consumed)].ConsumedAt);
            Assert.AreEqual(RefreshFailureReason.TheftDetected, (await RefreshAsync(current)).FailureReason);
        }

        [TestMethod]
        public async Task RefreshAsync_ConsumedRowFromBeforeTheUpgrade_IsStillTheft()
        {
            string consumed = await StoreRowFromBeforeTheUpgradeAsync(consumedAt: _clock.GetUtcNow().UtcDateTime.AddDays(-1));
            await StoreRowFromBeforeTheUpgradeAsync(consumedAt: null);

            RefreshResult result = await RefreshAsync(consumed);

            Assert.AreEqual(RefreshFailureReason.TheftDetected, result.FailureReason);
            Assert.IsTrue(_store.Tokens.Values.All(row => row.IsInvalidated));
        }

        private RefreshTokenService BuildService(IRefreshClaimsResolver? resolver = null)
        {
            return new RefreshTokenService(
                _store, RefreshTokenLifetime, accessTokenLifetime: null, auditLogger: null, resolver, ConcurrentSessionPolicy.AllowMultiple, _clock);
        }

        private Task<string> StartFamilyAsync()
        {
            return BuildService().CreateRefreshTokenAsync("user-1", "user", null, null);
        }

        private Task<RefreshResult> RefreshAsync(string token)
        {
            return BuildService().RefreshAsync(token, _jwtTokenService);
        }

        private async Task<string> RefreshSuccessfullyAsync(string token)
        {
            RefreshResult result = await RefreshAsync(token);
            Assert.IsTrue(result.Success, $"Refused: {result.FailureReason}.");
            return result.NewRefreshToken!;
        }

        /// <summary>
        /// Stores a row as the version before <see cref="StoredRefreshToken.ReplacesTokenHash"/> left it, in one family:
        /// with no link, even where it replaced another.
        /// </summary>
        private async Task<string> StoreRowFromBeforeTheUpgradeAsync(DateTime? consumedAt)
        {
            string rawToken = SecureToken.Generate();
            DateTime now = _clock.GetUtcNow().UtcDateTime;
            await _store.StoreAsync(new StoredRefreshToken
            {
                TokenHash = SecureToken.Hash(rawToken),
                Subject = "user-1",
                AuthType = "user",
                FamilyId = "family-from-before",
                ReplacesTokenHash = null,
                CreatedAt = now,
                ExpiresAt = now + RefreshTokenLifetime,
                ConsumedAt = consumedAt,
            });
            return rawToken;
        }
    }
}
