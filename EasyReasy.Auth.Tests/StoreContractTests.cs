namespace EasyReasy.Auth.Tests
{
    /// <summary>
    /// <see cref="StoreContract"/> passes the stores that keep the contract, and names the broken rule for each way of
    /// getting it wrong. The tests match on the message because the message is all a developer gets from the check;
    /// failure codes would be public API that nothing but these tests reads.
    /// </summary>
    [TestClass]
    public class StoreContractTests
    {
        [TestMethod]
        public async Task CheckRefreshTokenStoreAsync_CorrectStore_Passes()
        {
            await StoreContract.CheckRefreshTokenStoreAsync(new FakeRefreshTokenStore(), "user-1");
        }

        [TestMethod]
        public async Task CheckRefreshTokenStoreAsync_StoreAlreadyHoldingRows_PassesAndLeavesThemAlone()
        {
            FakeRefreshTokenStore store = new FakeRefreshTokenStore();
            RefreshTokenService service = new RefreshTokenService(store);
            string rawToken = await service.CreateRefreshTokenAsync("user-1", "user", null, null);

            await StoreContract.CheckRefreshTokenStoreAsync(store, "user-1");
            await StoreContract.CheckRefreshTokenStoreAsync(store, "user-1");

            StoredRefreshToken existing = store.Tokens[SecureToken.Hash(rawToken)];
            Assert.IsNull(existing.ConsumedAt);
            Assert.IsFalse(existing.IsInvalidated);
        }

        [TestMethod]
        [DataRow(StoreFault.PlainInequality, "IS DISTINCT FROM")]
        [DataRow(StoreFault.DropsLink, "ReplacesTokenHash must read back as it was stored")]
        [DataRow(StoreFault.ConsumesSuccessors, "issued in exchange for the presented one must stay unconsumed")]
        [DataRow(StoreFault.ConsumesPresented, "The presented token must stay unconsumed")]
        [DataRow(StoreFault.ConsumesOneStepOnly, "every other token of the family")]
        [DataRow(StoreFault.ConsumesOtherFamilies, "Another family's first token must stay unconsumed")]
        [DataRow(StoreFault.OverwritesConsumedAt, "must leave the ConsumedAt")]
        [DataRow(StoreFault.ShiftsConsumedAt, "must read back as the UTC time the call was given")]
        [DataRow(StoreFault.ConsumeInvalidates, "must not invalidate any token")]
        [DataRow(StoreFault.InvalidationSkipsConsumed, "must reach its consumed tokens too")]
        [DataRow(StoreFault.InvalidatesOtherFamilies, "must leave another family alone")]
        public async Task CheckRefreshTokenStoreAsync_FaultyStore_ThrowsNamingTheBrokenRule(StoreFault fault, string expectedRule)
        {
            StoreContractException broken = await Assert.ThrowsExceptionAsync<StoreContractException>(
                () => StoreContract.CheckRefreshTokenStoreAsync(new FaultyRefreshTokenStore(fault), "user-1"));

            Assert.IsTrue(broken.Failures.Any(failure => failure.Contains(expectedRule)), broken.Message);
            StringAssert.Contains(broken.Message, expectedRule);
        }

        [TestMethod]
        [DataRow(StoreFault.PlainInequality, "IS DISTINCT FROM")]
        [DataRow(StoreFault.DropsLink, "ReplacesTokenHash must read back as it was stored")]
        public async Task CheckOAuthServerStoreAsync_FaultyStore_ThrowsNamingTheBrokenRule(StoreFault fault, string expectedRule)
        {
            StoreContractException broken = await Assert.ThrowsExceptionAsync<StoreContractException>(
                () => StoreContract.CheckOAuthServerStoreAsync(new FaultyOAuthServerStore(fault), "client-1", "grant-1", "person-1"));

            Assert.IsTrue(broken.Failures.Any(failure => failure.Contains(expectedRule)), broken.Message);
        }
    }
}
