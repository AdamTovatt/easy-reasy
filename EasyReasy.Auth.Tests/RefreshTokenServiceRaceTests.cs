namespace EasyReasy.Auth.Tests
{
    /// <summary>
    /// A refresh that another request lands in the middle of, before it consumes what it supersedes or before it stores
    /// the next token: a logout, the same token presented again, or another successor of the token it replaced.
    /// </summary>
    [TestClass]
    public class RefreshTokenServiceRaceTests
    {
        private readonly InterceptingRefreshTokenStore _store = new InterceptingRefreshTokenStore();
        private readonly JwtTokenService _jwtTokenService = new JwtTokenService("super_secret_key_12345_12345_12345", "test-issuer");
        private readonly RefreshTokenService _service;

        public RefreshTokenServiceRaceTests()
        {
            _service = new RefreshTokenService(_store);
        }

        [TestMethod]
        public async Task RefreshAsync_LogoutDuringTheRefresh_FailsAndLeavesNoLiveToken()
        {
            string rawToken = await StartFamilyAsync();
            _store.BeforeNextStore(() => _service.LogoutAsync(rawToken));

            RefreshResult result = await RefreshAsync(rawToken);

            Assert.IsFalse(result.Success);
            Assert.AreEqual(RefreshFailureReason.TokenInvalidated, result.FailureReason);
            Assert.AreEqual(2, _store.Inner.Tokens.Count);
            AssertNoLiveToken();
        }

        [TestMethod]
        public async Task RefreshAsync_PresentedTokensRowDeletedDuringTheRefresh_FailsAndLeavesNoLiveToken()
        {
            string rawToken = await StartFamilyAsync();
            _store.BeforeNextStore(() =>
            {
                _store.Inner.DeleteExpired(DateTime.MaxValue);
                return Task.CompletedTask;
            });

            RefreshResult result = await RefreshAsync(rawToken);

            Assert.AreEqual(RefreshFailureReason.TokenInvalidated, result.FailureReason);
            Assert.AreEqual(1, _store.Inner.Tokens.Count);
            AssertNoLiveToken();
        }

        [TestMethod]
        public async Task RefreshAsync_SameTokenPresentedDuringTheRefresh_BothSucceedAndOnlyOneOfTheirTokensCanBeUsed()
        {
            string rawToken = await StartFamilyAsync();
            RefreshResult? second = null;
            _store.BeforeNextStore(async () => second = await RefreshAsync(rawToken));

            RefreshResult first = await RefreshAsync(rawToken);

            Assert.IsTrue(first.Success);
            Assert.IsTrue(second?.Success);
            Assert.IsTrue((await RefreshAsync(first.NewRefreshToken!)).Success);
            Assert.AreEqual(RefreshFailureReason.TheftDetected, (await RefreshAsync(second!.NewRefreshToken!)).FailureReason);
        }

        [TestMethod]
        public async Task RefreshAsync_OtherSuccessorPresentedBeforeTheConsume_LeavesNoLiveToken()
        {
            string rawToken = await StartFamilyAsync();
            string one = await RefreshSuccessfullyAsync(rawToken);
            string other = await RefreshSuccessfullyAsync(rawToken);
            RefreshResult? otherResult = null;
            _store.BeforeNextConsume(async () => otherResult = await RefreshAsync(other));

            RefreshResult oneResult = await RefreshAsync(one);

            Assert.IsTrue(otherResult?.Success);
            Assert.AreEqual(RefreshFailureReason.TheftDetected, oneResult.FailureReason);
            AssertNoLiveToken();
        }

        [TestMethod]
        public async Task RefreshAsync_OtherSuccessorPresentedBeforeTheStore_LeavesNoLiveToken()
        {
            string rawToken = await StartFamilyAsync();
            string one = await RefreshSuccessfullyAsync(rawToken);
            string other = await RefreshSuccessfullyAsync(rawToken);
            RefreshResult? otherResult = null;
            _store.BeforeNextStore(async () => otherResult = await RefreshAsync(other));

            RefreshResult oneResult = await RefreshAsync(one);

            Assert.AreEqual(RefreshFailureReason.TheftDetected, otherResult?.FailureReason);
            Assert.AreEqual(RefreshFailureReason.TokenInvalidated, oneResult.FailureReason);
            AssertNoLiveToken();
        }

        [TestMethod]
        public async Task RefreshAsync_RetrysTokenUsedWhileTheAbandonedRequestStillRuns_IsTheftAndLeavesNoLiveToken()
        {
            string rawToken = await StartFamilyAsync();
            RefreshResult? afterRetry = null;
            _store.BeforeNextStore(async () =>
            {
                string retried = await RefreshSuccessfullyAsync(rawToken);
                afterRetry = await RefreshAsync(retried);
            });

            RefreshResult abandoned = await RefreshAsync(rawToken);

            Assert.IsTrue(afterRetry?.Success);
            Assert.AreEqual(RefreshFailureReason.TheftDetected, abandoned.FailureReason);
            AssertNoLiveToken();
        }

        private Task<string> StartFamilyAsync()
        {
            return _service.CreateRefreshTokenAsync("user-1", "user", null, null);
        }

        private Task<RefreshResult> RefreshAsync(string rawToken)
        {
            return _service.RefreshAsync(rawToken, _jwtTokenService);
        }

        private async Task<string> RefreshSuccessfullyAsync(string rawToken)
        {
            RefreshResult result = await RefreshAsync(rawToken);
            Assert.IsTrue(result.Success, $"Refused: {result.FailureReason}.");
            return result.NewRefreshToken!;
        }

        private void AssertNoLiveToken()
        {
            Assert.IsTrue(_store.Inner.Tokens.Values.All(token => token.IsInvalidated));
        }

        /// <summary>
        /// Passes every call to a <see cref="FakeRefreshTokenStore"/>, and runs something once just before the next
        /// consume or the next token is stored.
        /// </summary>
        private sealed class InterceptingRefreshTokenStore : IRefreshTokenStore
        {
            private Func<Task>? _beforeNextStore;
            private Func<Task>? _beforeNextConsume;

            public FakeRefreshTokenStore Inner { get; } = new FakeRefreshTokenStore();

            public void BeforeNextStore(Func<Task> action)
            {
                _beforeNextStore = action;
            }

            public void BeforeNextConsume(Func<Task> action)
            {
                _beforeNextConsume = action;
            }

            public async Task StoreAsync(StoredRefreshToken refreshToken, CancellationToken cancellationToken = default)
            {
                await RunOnceAsync(ref _beforeNextStore);
                await Inner.StoreAsync(refreshToken, cancellationToken);
            }

            public async Task ConsumeSupersededAsync(string familyId, string presentedTokenHash, DateTime consumedAt, CancellationToken cancellationToken = default)
            {
                await RunOnceAsync(ref _beforeNextConsume);
                await Inner.ConsumeSupersededAsync(familyId, presentedTokenHash, consumedAt, cancellationToken);
            }

            private static Task RunOnceAsync(ref Func<Task>? action)
            {
                return Interlocked.Exchange(ref action, null)?.Invoke() ?? Task.CompletedTask;
            }

            public Task<StoredRefreshToken?> GetByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default) => Inner.GetByTokenHashAsync(tokenHash, cancellationToken);

            public Task InvalidateFamilyAsync(string familyId, CancellationToken cancellationToken = default) => Inner.InvalidateFamilyAsync(familyId, cancellationToken);

            public Task<int> InvalidateAllFamiliesForUserAsync(string subject, CancellationToken cancellationToken = default) => Inner.InvalidateAllFamiliesForUserAsync(subject, cancellationToken);
        }
    }
}
