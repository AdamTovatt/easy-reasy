using System.Net;
using System.Net.Http.Json;

namespace EasyReasy.Auth.Tests
{
    /// <summary>
    /// A resolver's denial on the wire: the body refresh route, the cookie refresh route and an application's own cookie
    /// refresh through <see cref="BrowserSessionRefreshResult.ToHttpResult"/> answer
    /// <see cref="RefreshClaimsDecision.Deny(string)"/> with a <c>401</c> problem details body carrying the reason, and
    /// the bare <see cref="RefreshClaimsDecision.Deny()"/> with a bare <c>401</c>, leaving the token unconsumed either
    /// way.
    /// </summary>
    [TestClass]
    public class RefreshDenialEndpointTests
    {
        private const string BodyRefresh = "/api/auth/refresh";
        private const string CookieRefresh = RefreshTokenCookieProviderSupport.SessionPath + "/refresh";

        [TestMethod]
        public async Task BodyRefresh_ResolverDeniesWithAReason_Answers401ProblemDetailsWithItAndKeepsTheToken()
        {
            await using RefreshTokenCookieTestApp host = await StartDenyingAsync("session_idle");
            string token = await host.StartSessionAsync();

            using HttpResponseMessage response = await host.Client.PostAsJsonAsync(BodyRefresh, new RefreshRequest(token));

            await AssertReasonedDenialAsync(response, "session_idle");
            Assert.IsNull(host.Store.Tokens[SecureToken.Hash(token)].ConsumedAt);
        }

        [TestMethod]
        [DataRow(CookieRefresh)]
        [DataRow(RefreshTokenCookieTestApp.OwnRefreshPath)]
        public async Task CookieRefresh_ResolverDeniesWithAReason_Answers401ProblemDetailsWithItKeepsTheTokenAndExpiresTheCookie(string path)
        {
            await using RefreshTokenCookieTestApp host = await StartDenyingAsync("session_idle");
            string token = await host.StartSessionAsync();

            using HttpResponseMessage response = await host.PostAsync(path, refreshTokenCookie: token);

            await AssertReasonedDenialAsync(response, "session_idle");
            Assert.IsNull(host.Store.Tokens[SecureToken.Hash(token)].ConsumedAt);
            CollectionAssert.AreEqual(new[] { RefreshTokenCookieTestApp.ClearedRefreshCookie }, RefreshTokenCookieTestApp.SetCookieHeaders(response));
        }

        [TestMethod]
        public async Task BodyRefresh_ResolverDeniesWithoutAReason_AnswersABare401()
        {
            await using RefreshTokenCookieTestApp host = await StartDenyingAsync(reason: null);
            string token = await host.StartSessionAsync();

            using HttpResponseMessage response = await host.Client.PostAsJsonAsync(BodyRefresh, new RefreshRequest(token));

            await AssertBareUnauthorizedAsync(response);
            Assert.IsNull(host.Store.Tokens[SecureToken.Hash(token)].ConsumedAt);
        }

        [TestMethod]
        [DataRow(CookieRefresh)]
        [DataRow(RefreshTokenCookieTestApp.OwnRefreshPath)]
        public async Task CookieRefresh_ResolverDeniesWithoutAReason_AnswersABare401AndExpiresTheCookie(string path)
        {
            await using RefreshTokenCookieTestApp host = await StartDenyingAsync(reason: null);
            string token = await host.StartSessionAsync();

            using HttpResponseMessage response = await host.PostAsync(path, refreshTokenCookie: token);

            await AssertBareUnauthorizedAsync(response);
            Assert.IsNull(host.Store.Tokens[SecureToken.Hash(token)].ConsumedAt);
            CollectionAssert.AreEqual(new[] { RefreshTokenCookieTestApp.ClearedRefreshCookie }, RefreshTokenCookieTestApp.SetCookieHeaders(response));
        }

        [TestMethod]
        public async Task CookieRefresh_ResolverDeniesWithAReasonAndDelayOn_CountsAsAnyRefusedRefresh()
        {
            await using RefreshTokenCookieTestApp host = await StartDenyingAsync("session_idle", RefreshTokenCookieTestApp.SlowAfterOneFailure);
            string token = await host.StartSessionAsync();

            using HttpResponseMessage denied = await host.PostAsync(CookieRefresh, refreshTokenCookie: token);
            TimeSpan delayed = await RefreshTokenCookieTestApp.TimeAsync(() => host.PostAsync(CookieRefresh));

            Assert.AreEqual(HttpStatusCode.Unauthorized, denied.StatusCode);
            Assert.IsTrue(delayed >= TimeSpan.FromMilliseconds(900), $"Took {delayed}.");
        }

        [TestMethod]
        public async Task BodyRefresh_ResolverDeniesWithAReasonAndDelayOn_CountsAsAnyRefusedRefresh()
        {
            await using RefreshTokenCookieTestApp host = await StartDenyingAsync("session_idle", RefreshTokenCookieTestApp.SlowAfterOneFailure);
            string token = await host.StartSessionAsync();

            using HttpResponseMessage denied = await host.Client.PostAsJsonAsync(BodyRefresh, new RefreshRequest(token));
            TimeSpan delayed = await RefreshTokenCookieTestApp.TimeAsync(() => host.Client.PostAsJsonAsync(BodyRefresh, new RefreshRequest(token)));

            Assert.AreEqual(HttpStatusCode.Unauthorized, denied.StatusCode);
            Assert.IsTrue(delayed >= TimeSpan.FromMilliseconds(900), $"Took {delayed}.");
        }

        private static Task<RefreshTokenCookieTestApp> StartDenyingAsync(string? reason, Action<ProgressiveDelayOptions>? progressiveDelay = null)
        {
            FakeRefreshClaimsResolver resolver = new FakeRefreshClaimsResolver(_ =>
                reason is null ? RefreshClaimsDecision.Deny() : RefreshClaimsDecision.Deny(reason));
            return RefreshTokenCookieTestApp.StartAsync(claimsResolver: resolver, progressiveDelay: progressiveDelay);
        }

        private static async Task AssertReasonedDenialAsync(HttpResponseMessage response, string reason)
        {
            Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.AreEqual("application/problem+json", response.Content.Headers.ContentType?.MediaType);
            // The body the README shows.
            Assert.AreEqual(
                $"{{\"type\":\"https://tools.ietf.org/html/rfc9110#section-15.5.2\",\"title\":\"Unauthorized\",\"status\":401,\"reason\":\"{reason}\"}}",
                await response.Content.ReadAsStringAsync());
        }

        private static async Task AssertBareUnauthorizedAsync(HttpResponseMessage response)
        {
            Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.AreEqual("", await response.Content.ReadAsStringAsync());
        }
    }
}
