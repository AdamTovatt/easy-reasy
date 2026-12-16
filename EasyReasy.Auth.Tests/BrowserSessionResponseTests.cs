namespace EasyReasy.Auth.Tests
{
    [TestClass]
    public class BrowserSessionResponseTests
    {
        [TestMethod]
        public void Constructor_AuthResponseWithRefreshToken_KeepsOnlyTheAccessTokenAndItsExpiry()
        {
            BrowserSessionResponse body = new BrowserSessionResponse(new AuthResponse("access-1", "2026-03-01T13:00:00Z", "refresh-1"));

            Assert.AreEqual("access-1", body.Token);
            Assert.AreEqual("2026-03-01T13:00:00Z", body.ExpiresAt);
        }

        [TestMethod]
        public void ToJson_Always_WritesTheAccessTokenAndExpiryOnly()
        {
            BrowserSessionResponse body = new BrowserSessionResponse(new AuthResponse("access-1", "2026-03-01T13:00:00Z", "refresh-1"));

            Assert.AreEqual("{\"token\":\"access-1\",\"expiresAt\":\"2026-03-01T13:00:00Z\"}", body.ToJson());
        }

        [TestMethod]
        public void ToString_Always_RedactsTheAccessToken()
        {
            BrowserSessionResponse body = new BrowserSessionResponse(new AuthResponse("access-1", "2026-03-01T13:00:00Z", "refresh-1"));

            Assert.IsFalse(body.ToString().Contains("access-1"), body.ToString());
            StringAssert.Contains(body.ToString(), "2026-03-01T13:00:00Z");
        }
    }
}
