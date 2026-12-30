namespace EasyReasy.Auth.Testing.Tests
{
    /// <summary>
    /// <see cref="InMemoryCompletedFlowStore"/> keeps the store contract: the first claim of an id wins, and the sweep's
    /// delete removes exactly the expired ones.
    /// </summary>
    [TestClass]
    public class InMemoryCompletedFlowStoreTests
    {
        private static readonly DateTime Now = new DateTime(2026, 11, 21, 12, 0, 0, DateTimeKind.Utc);

        [TestMethod]
        public async Task TryClaimAsync_SameIdAgain_OnlyTheFirstWinsAndItsExpiryIsKept()
        {
            InMemoryCompletedFlowStore store = new InMemoryCompletedFlowStore();

            Assert.IsTrue(await store.TryClaimAsync("flow", Now));
            Assert.IsFalse(await store.TryClaimAsync("flow", Now.AddMinutes(1)));
            Assert.IsTrue(await store.TryClaimAsync("FLOW", Now), "Ids are case-sensitive.");

            Assert.AreEqual(Now, store.CompletedFlows["flow"]);
        }

        [TestMethod]
        public async Task TryClaimAsync_ManyClaimsOfOneIdAtOnce_OneWins()
        {
            InMemoryCompletedFlowStore store = new InMemoryCompletedFlowStore();

            bool[] claims = await Task.WhenAll(Enumerable.Range(0, 64).Select(_ => Task.Run(() => store.TryClaimAsync("flow", Now))));

            Assert.AreEqual(1, claims.Count(claimed => claimed));
        }

        [TestMethod]
        public async Task DeleteExpiredAsync_ExpiredAndUnexpiredFlows_DeletesThoseAtOrBeforeTheTimeOnly()
        {
            InMemoryCompletedFlowStore store = new InMemoryCompletedFlowStore();
            await store.TryClaimAsync("before", Now.AddSeconds(-1));
            await store.TryClaimAsync("at", Now);
            await store.TryClaimAsync("after", Now.AddSeconds(1));

            await store.DeleteExpiredAsync(Now);

            CollectionAssert.AreEqual(new[] { "after" }, store.CompletedFlows.Keys.ToArray());
        }
    }
}
