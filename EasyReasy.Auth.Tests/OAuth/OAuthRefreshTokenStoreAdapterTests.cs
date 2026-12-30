namespace EasyReasy.Auth.Tests
{
    /// <summary>
    /// <see cref="OAuthRefreshTokenStoreAdapter"/> carries the link and the consume through to the application's store.
    /// Rotation writes the link but never reads it, so the way back is shown here rather than through the endpoint.
    /// </summary>
    [TestClass]
    public class OAuthRefreshTokenStoreAdapterTests
    {
        private static readonly DateTime Now = new DateTime(2026, 11, 21, 12, 0, 0, DateTimeKind.Utc);

        [TestMethod]
        public async Task GetByTokenHashAsync_StoredThroughTheAdapter_ReadsTheLinkBack()
        {
            OAuthRefreshTokenStoreAdapter adapter = await CreateAdapterWithTwoTokensAsync();

            Assert.IsNull((await adapter.GetByTokenHashAsync("first"))!.ReplacesTokenHash);
            Assert.AreEqual("first", (await adapter.GetByTokenHashAsync("successor"))!.ReplacesTokenHash);
        }

        [TestMethod]
        public async Task ConsumeSupersededAsync_SuccessorPresented_ConsumesTheTokenItReplacedAtTheTimeGiven()
        {
            OAuthRefreshTokenStoreAdapter adapter = await CreateAdapterWithTwoTokensAsync();

            await adapter.ConsumeSupersededAsync("family-1", "successor", Now);

            Assert.AreEqual(Now, (await adapter.GetByTokenHashAsync("first"))!.ConsumedAt);
            Assert.IsNull((await adapter.GetByTokenHashAsync("successor"))!.ConsumedAt);
        }

        private static async Task<OAuthRefreshTokenStoreAdapter> CreateAdapterWithTwoTokensAsync()
        {
            OAuthRefreshTokenStoreAdapter adapter = new OAuthRefreshTokenStoreAdapter(new InMemoryOAuthServerStore(), "client-1", "grant-1");
            await adapter.StoreAsync(Token("first", null));
            await adapter.StoreAsync(Token("successor", "first"));
            return adapter;
        }

        private static StoredRefreshToken Token(string hash, string? replacesTokenHash)
        {
            return new StoredRefreshToken
            {
                TokenHash = hash,
                Subject = "person-1",
                AuthType = "user",
                FamilyId = "family-1",
                ReplacesTokenHash = replacesTokenHash,
                CreatedAt = Now,
                ExpiresAt = Now.AddDays(30),
            };
        }
    }
}
