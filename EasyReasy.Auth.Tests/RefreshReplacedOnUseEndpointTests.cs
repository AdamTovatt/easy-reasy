using System.Net;
using System.Text.Json;
using static EasyReasy.Auth.Tests.RefreshTokenCookieProviderSupport;

namespace EasyReasy.Auth.Tests
{
    /// <summary>
    /// The replaced-on-use rule over HTTP on the body route, the mapped cookie refresh and an endpoint of the
    /// application's own on the cookie helper: a lost reply is retried with the same token, and a token whose replacement
    /// was used is refused. <see cref="RefreshTokenReplacedOnUseTests"/> covers the rule itself.
    /// </summary>
    [TestClass]
    public class RefreshReplacedOnUseEndpointTests
    {
        private const string BodyRefresh = "/api/auth/refresh";
        private const string CookieRefresh = SessionPath + "/refresh";

        [TestMethod]
        [DataRow(BodyRefresh)]
        [DataRow(CookieRefresh)]
        [DataRow(RefreshTokenCookieTestApp.OwnRefreshPath)]
        public async Task Refresh_SameTokenAfterALostReply_AnswersATokenThatWorks(string path)
        {
            await using RefreshTokenCookieTestApp host = await RefreshTokenCookieTestApp.StartAsync();
            string token = await host.StartSessionAsync();
            await RefreshSuccessfullyAsync(host, path, token);

            string retried = await RefreshSuccessfullyAsync(host, path, token);

            await RefreshSuccessfullyAsync(host, path, retried);
            Assert.AreEqual(0, host.Store.InvalidatedFamilyIds.Count);
        }

        [TestMethod]
        [DataRow(BodyRefresh)]
        [DataRow(CookieRefresh)]
        [DataRow(RefreshTokenCookieTestApp.OwnRefreshPath)]
        public async Task Refresh_TokenWhoseReplacementWasUsed_Answers401AndEndsTheSession(string path)
        {
            await using RefreshTokenCookieTestApp host = await RefreshTokenCookieTestApp.StartAsync();
            string token = await host.StartSessionAsync();
            string replacement = await RefreshSuccessfullyAsync(host, path, token);
            string live = await RefreshSuccessfullyAsync(host, path, replacement);

            using HttpResponseMessage reuse = await RefreshAsync(host, path, token);
            using HttpResponseMessage afterReuse = await RefreshAsync(host, path, live);

            Assert.AreEqual(HttpStatusCode.Unauthorized, reuse.StatusCode);
            Assert.AreEqual(HttpStatusCode.Unauthorized, afterReuse.StatusCode);
            Assert.IsTrue(host.Store.Tokens.Values.All(row => row.IsInvalidated));
        }

        private static Task<HttpResponseMessage> RefreshAsync(RefreshTokenCookieTestApp host, string path, string token)
        {
            return path == BodyRefresh
                ? host.PostAsync(path, json: new RefreshRequest(token).ToJson())
                : host.PostAsync(path, refreshTokenCookie: token);
        }

        private static async Task<string> RefreshSuccessfullyAsync(RefreshTokenCookieTestApp host, string path, string token)
        {
            using HttpResponseMessage response = await RefreshAsync(host, path, token);
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
            if (path != BodyRefresh)
            {
                return RefreshTokenCookieTestApp.RefreshTokenCookieValue(response)!;
            }

            using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return body.RootElement.GetProperty("refreshToken").GetString()!;
        }
    }
}
