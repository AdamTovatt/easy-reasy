using Microsoft.AspNetCore.Builder;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace EasyReasy.Auth.Tests
{
    /// <summary>
    /// Every issuer of a browser session with the refresh-token cookie on: the cookie routes
    /// <see cref="AuthApplicationBuilderExtensions.AddRefreshTokenCookieEndpoints"/> maps, a provider sign-in on
    /// <see cref="ExternalSignInEndpoint.HandleAsync"/> marked with
    /// <see cref="RefreshTokenCookieEndpointConventionBuilderExtensions.WithRefreshTokenCookie"/>, and an application's
    /// own endpoints on the <see cref="HttpContextExtensions"/> helpers. No cookie-mode body carries a refresh token,
    /// and the body routes beside them answer as before.
    /// </summary>
    [TestClass]
    public class RefreshTokenCookieEndpointTests
    {
        private const string Login = RefreshTokenCookieProviderSupport.SessionPath + "/login";
        private const string Refresh = RefreshTokenCookieProviderSupport.SessionPath + "/refresh";
        private const string Logout = RefreshTokenCookieProviderSupport.SessionPath + "/logout";
        private const string ClearedRefreshCookie = RefreshTokenCookieTestApp.ClearedRefreshCookie;
        private const string ClearedAccessCookie = "__Secure-access_token=; max-age=0; path=/files; secure; samesite=strict; httponly";

        [TestMethod]
        public async Task CookieLogin_Success_SetsTheStoredRefreshTokenInTheCookieAndAnswersWithoutIt()
        {
            await using RefreshTokenCookieTestApp host = await RefreshTokenCookieTestApp.StartAsync();

            using HttpResponseMessage response = await host.PostAsync(Login, json: RefreshTokenCookieTestApp.LoginBody);

            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
            Assert.AreEqual("no-store", response.Headers.CacheControl?.ToString());
            string refreshToken = AssertFreshRefreshCookie(response);
            Assert.IsTrue(host.Store.Tokens.ContainsKey(SecureToken.Hash(refreshToken)));
            await AssertBrowserBodyAsync(response);
        }

        [TestMethod]
        public async Task CookieLogin_WrongPassword_Answers401AndSetsNoCookie()
        {
            await using RefreshTokenCookieTestApp host = await RefreshTokenCookieTestApp.StartAsync();

            using HttpResponseMessage response = await host.PostAsync(Login, json: "{\"username\":\"alice\",\"password\":\"wrong\"}");

            Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.AreEqual(0, RefreshTokenCookieTestApp.SetCookieHeaders(response).Length);
        }

        [TestMethod]
        public async Task CookieRefresh_TrustedRequest_RotatesTheTokenRewritesTheCookieAndAnswersWithoutIt()
        {
            await using RefreshTokenCookieTestApp host = await RefreshTokenCookieTestApp.StartAsync();
            string oldToken = await host.StartSessionAsync();

            using HttpResponseMessage response = await host.PostAsync(Refresh, refreshTokenCookie: oldToken);

            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
            Assert.AreEqual("no-store", response.Headers.CacheControl?.ToString());
            string newToken = AssertFreshRefreshCookie(response);
            Assert.AreNotEqual(oldToken, newToken);
            Assert.IsNotNull(host.Store.Tokens[SecureToken.Hash(oldToken)].ConsumedAt);
            await AssertBrowserBodyAsync(response);
        }

        [TestMethod]
        [DataRow("https://evil.example.com")]
        [DataRow("https://sub.app.example.com")]
        [DataRow("http://app.example.com")]
        [DataRow("null")]
        [DataRow(null)]
        public async Task CookieRefresh_OriginNotAllowed_Answers403AndChangesNothing(string? origin)
        {
            await using RefreshTokenCookieTestApp host = await RefreshTokenCookieTestApp.StartAsync();
            string token = await host.StartSessionAsync();

            using HttpResponseMessage response = await host.PostAsync(Refresh, origin: origin, refreshTokenCookie: token);

            Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.AreEqual(0, RefreshTokenCookieTestApp.SetCookieHeaders(response).Length);
            Assert.IsNull(host.Store.Tokens[SecureToken.Hash(token)].ConsumedAt);
        }

        [TestMethod]
        public async Task CookieRefresh_NoCookie_Answers400AndClearsTheCookie()
        {
            await using RefreshTokenCookieTestApp host = await RefreshTokenCookieTestApp.StartAsync();

            using HttpResponseMessage response = await host.PostAsync(Refresh);

            Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
            CollectionAssert.AreEqual(new[] { ClearedRefreshCookie }, RefreshTokenCookieTestApp.SetCookieHeaders(response));
        }

        [TestMethod]
        public async Task CookieRefresh_DelayOnAndNoCredentialTried_IsNotCountedWhileARefusedTokenIs()
        {
            // A signed-out page checking for a session on each load, or a page of a refused origin, tries no
            // credential, so neither may push a shared address into the delay; a refused token does.
            await using RefreshTokenCookieTestApp host = await RefreshTokenCookieTestApp.StartAsync(progressiveDelay: SlowAfterOneFailure);

            for (int attempt = 0; attempt < 3; attempt++)
            {
                using HttpResponseMessage noCookie = await host.PostAsync(Refresh);
                using HttpResponseMessage refusedOrigin = await host.PostAsync(Refresh, origin: "https://evil.example.com", refreshTokenCookie: "any");
                Assert.AreEqual(HttpStatusCode.BadRequest, noCookie.StatusCode);
                Assert.AreEqual(HttpStatusCode.Forbidden, refusedOrigin.StatusCode);
            }

            TimeSpan uncounted = await TimeAsync(() => host.PostAsync(Refresh));
            using HttpResponseMessage refusedToken = await host.PostAsync(Refresh, refreshTokenCookie: "unknown-refresh-token");
            TimeSpan counted = await TimeAsync(() => host.PostAsync(Refresh));

            Assert.IsTrue(uncounted < TimeSpan.FromMilliseconds(500), $"Took {uncounted}.");
            Assert.AreEqual(HttpStatusCode.Unauthorized, refusedToken.StatusCode);
            Assert.IsTrue(counted >= TimeSpan.FromMilliseconds(900), $"Took {counted}.");
        }

        [TestMethod]
        public async Task CookieRefresh_DelayOnAndRefreshSucceeds_ClearsTheCount()
        {
            await using RefreshTokenCookieTestApp host = await RefreshTokenCookieTestApp.StartAsync(progressiveDelay: SlowAfterOneFailure);
            string token = await host.StartSessionAsync();
            using HttpResponseMessage refusedToken = await host.PostAsync(Refresh, refreshTokenCookie: "unknown-refresh-token");

            using HttpResponseMessage refreshed = await host.PostAsync(Refresh, refreshTokenCookie: token);
            TimeSpan afterSuccess = await TimeAsync(() => host.PostAsync(Refresh));

            Assert.AreEqual(HttpStatusCode.Unauthorized, refusedToken.StatusCode);
            Assert.AreEqual(HttpStatusCode.OK, refreshed.StatusCode);
            Assert.IsTrue(afterSuccess < TimeSpan.FromMilliseconds(500), $"Took {afterSuccess}.");
        }

        [TestMethod]
        public async Task CookieRefresh_UnknownToken_Answers401AndClearsTheCookie()
        {
            await using RefreshTokenCookieTestApp host = await RefreshTokenCookieTestApp.StartAsync();

            using HttpResponseMessage response = await host.PostAsync(Refresh, refreshTokenCookie: "unknown-refresh-token");

            Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
            CollectionAssert.AreEqual(new[] { ClearedRefreshCookie }, RefreshTokenCookieTestApp.SetCookieHeaders(response));
        }

        [TestMethod]
        public async Task CookieRefresh_UsedTokenPresentedAgain_ClearsTheCookieAndRevokesTheFamily()
        {
            await using RefreshTokenCookieTestApp host = await RefreshTokenCookieTestApp.StartAsync();
            string oldToken = await host.StartSessionAsync();
            string familyId = host.Store.Tokens[SecureToken.Hash(oldToken)].FamilyId;
            using HttpResponseMessage first = await host.PostAsync(Refresh, refreshTokenCookie: oldToken);
            Assert.AreEqual(HttpStatusCode.OK, first.StatusCode);
            string newToken = RefreshTokenCookieTestApp.RefreshTokenCookieValue(first)!;

            // A second tab that refreshes with the token the first just used ends the session: rotation and reuse
            // detection are unchanged, so tabs must serialize their refreshes.
            using HttpResponseMessage replay = await host.PostAsync(Refresh, refreshTokenCookie: oldToken);
            using HttpResponseMessage afterReplay = await host.PostAsync(Refresh, refreshTokenCookie: newToken);

            CollectionAssert.Contains(host.Store.InvalidatedFamilyIds.ToArray(), familyId);
            Assert.AreEqual(HttpStatusCode.Unauthorized, replay.StatusCode);
            CollectionAssert.AreEqual(new[] { ClearedRefreshCookie }, RefreshTokenCookieTestApp.SetCookieHeaders(replay));
            Assert.AreEqual(HttpStatusCode.Unauthorized, afterReplay.StatusCode);
        }

        [TestMethod]
        public async Task CookieLogout_TrustedRequest_RevokesTheFamilyAndClearsTheCookie()
        {
            await using RefreshTokenCookieTestApp host = await RefreshTokenCookieTestApp.StartAsync();
            string token = await host.StartSessionAsync();

            using HttpResponseMessage response = await host.PostAsync(Logout, refreshTokenCookie: token);
            using HttpResponseMessage refresh = await host.PostAsync(Refresh, refreshTokenCookie: token);

            Assert.AreEqual(HttpStatusCode.NoContent, response.StatusCode);
            Assert.AreEqual("no-store", response.Headers.CacheControl?.ToString());
            CollectionAssert.AreEqual(new[] { ClearedRefreshCookie }, RefreshTokenCookieTestApp.SetCookieHeaders(response));
            Assert.AreEqual(HttpStatusCode.Unauthorized, refresh.StatusCode);
        }

        [TestMethod]
        public async Task CookieLogout_OriginNotAllowed_Answers204AndChangesNothing()
        {
            await using RefreshTokenCookieTestApp host = await RefreshTokenCookieTestApp.StartAsync();
            string token = await host.StartSessionAsync();

            using HttpResponseMessage response = await host.PostAsync(Logout, origin: "https://evil.example.com", refreshTokenCookie: token);
            using HttpResponseMessage refresh = await host.PostAsync(Refresh, refreshTokenCookie: token);

            Assert.AreEqual(HttpStatusCode.NoContent, response.StatusCode);
            Assert.AreEqual(0, RefreshTokenCookieTestApp.SetCookieHeaders(response).Length);
            Assert.AreEqual(0, host.Store.InvalidatedFamilyIds.Count);
            Assert.AreEqual(HttpStatusCode.OK, refresh.StatusCode);
        }

        [TestMethod]
        public async Task ProviderSignIn_MarkedForTheCookieButNoRefreshTokenIssued_ExpiresTheEarlierCookie()
        {
            // Otherwise the browser would keep an earlier user's cookie, and its next refresh would bring that session
            // back.
            await using RefreshTokenCookieTestApp host = await RefreshTokenCookieTestApp.StartAsync();
            string earlierToken = await host.StartSessionAsync();

            using HttpResponseMessage response = await host.PostAsync(
                RefreshTokenCookieTestApp.ProviderCookieWithoutRefreshTokenPath, refreshTokenCookie: earlierToken);

            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
            CollectionAssert.AreEqual(new[] { ClearedRefreshCookie }, RefreshTokenCookieTestApp.SetCookieHeaders(response));
            Assert.AreEqual("access-without-refresh", await ReadPropertyAsync(response, "token"));
        }

        [TestMethod]
        public async Task ProviderSignIn_MarkedForTheCookie_SetsTheCookieAndAnswersWithoutTheRefreshToken()
        {
            await using RefreshTokenCookieTestApp host = await RefreshTokenCookieTestApp.StartAsync();

            using HttpResponseMessage response = await host.PostAsync(RefreshTokenCookieTestApp.ProviderCookiePath);

            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
            AssertFreshRefreshCookie(response);
            await AssertBrowserBodyAsync(response);
        }

        [TestMethod]
        [DataRow("https://evil.example.com")]
        [DataRow("https://sub.app.example.com")]
        [DataRow("http://app.example.com")]
        [DataRow("null")]
        [DataRow(null)]
        public async Task CookieLogin_OriginNotAllowed_Answers403BeforeCheckingTheCredentials(string? origin)
        {
            // A cookie set for a page outside the list could never be read back, so its session would end at the
            // first refresh: the sign-in refuses before a credential is tried, a session started or a hook fired.
            RecordingAuditLogger auditLogger = new RecordingAuditLogger();
            await using RefreshTokenCookieTestApp host = await RefreshTokenCookieTestApp.StartAsync(auditLogger: auditLogger);

            using HttpResponseMessage response = await host.PostAsync(Login, origin: origin, json: RefreshTokenCookieTestApp.LoginBody);

            RefreshTokenCookieProviderSupport.AssertRefusedByTheGate(response);
            host.AssertNoSessionStarted(auditLogger);
        }

        [TestMethod]
        [DataRow("https://evil.example.com")]
        [DataRow(null)]
        public async Task ProviderSignIn_MarkedForTheCookieAndOriginNotAllowed_Answers403BeforeTheProviderRuns(string? origin)
        {
            RecordingAuditLogger auditLogger = new RecordingAuditLogger();
            await using RefreshTokenCookieTestApp host = await RefreshTokenCookieTestApp.StartAsync(auditLogger: auditLogger);

            using HttpResponseMessage response = await host.PostAsync(RefreshTokenCookieTestApp.ProviderCookiePath, origin: origin);

            RefreshTokenCookieProviderSupport.AssertRefusedByTheGate(response);
            host.AssertNoSessionStarted(auditLogger);
        }

        [TestMethod]
        public async Task ProviderSignIn_NotMarkedForTheCookieAndNoOrigin_StillAnswersWithTheRefreshToken()
        {
            // The gate belongs to the cookie transport: a native client's body sign-in sends no Origin.
            await using RefreshTokenCookieTestApp host = await RefreshTokenCookieTestApp.StartAsync();

            using HttpResponseMessage response = await host.PostAsync(RefreshTokenCookieTestApp.ProviderBodyPath, origin: null);

            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
            Assert.AreEqual(1, host.Store.Tokens.Count);
        }

        [TestMethod]
        [DataRow("https://evil.example.com")]
        [DataRow(null)]
        public async Task OwnSignIn_OriginNotAllowed_CanSetRefreshTokenCookieRefusesBeforeTheSessionStarts(string? origin)
        {
            await using RefreshTokenCookieTestApp host = await RefreshTokenCookieTestApp.StartAsync();

            using HttpResponseMessage response = await host.PostAsync(RefreshTokenCookieTestApp.OwnSignInPath, origin: origin);

            Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.AreEqual(0, RefreshTokenCookieTestApp.SetCookieHeaders(response).Length);
            host.AssertNoSessionStarted();
        }

        [TestMethod]
        public async Task OwnSignIn_SetRefreshTokenCookieWithSession_SetsTheCookieAndAnswersWithoutTheRefreshToken()
        {
            await using RefreshTokenCookieTestApp host = await RefreshTokenCookieTestApp.StartAsync();

            using HttpResponseMessage response = await host.PostAsync(RefreshTokenCookieTestApp.OwnSignInPath);

            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
            AssertFreshRefreshCookie(response);
            await AssertBrowserBodyAsync(response);
        }

        [TestMethod]
        public async Task OwnRefresh_SetRefreshTokenCookieWithRefreshResult_SetsTheNewTokenAndAnswersWithoutIt()
        {
            await using RefreshTokenCookieTestApp host = await RefreshTokenCookieTestApp.StartAsync();
            string oldToken = await host.StartSessionAsync();

            using HttpResponseMessage response = await host.PostAsync(
                RefreshTokenCookieTestApp.OwnRefreshResultPath, json: new RefreshRequest(oldToken).ToJson());

            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
            Assert.AreNotEqual(oldToken, AssertFreshRefreshCookie(response));
            await AssertBrowserBodyAsync(response);
        }

        [TestMethod]
        public async Task OwnRefresh_RefreshWithRefreshTokenCookie_RotatesAndAnswersWithoutTheRefreshToken()
        {
            await using RefreshTokenCookieTestApp host = await RefreshTokenCookieTestApp.StartAsync();
            string oldToken = await host.StartSessionAsync();

            using HttpResponseMessage response = await host.PostAsync(RefreshTokenCookieTestApp.OwnRefreshPath, refreshTokenCookie: oldToken);

            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
            Assert.AreNotEqual(oldToken, AssertFreshRefreshCookie(response));
            await AssertBrowserBodyAsync(response);
        }

        [TestMethod]
        public async Task OwnRefresh_OriginNotAllowed_Answers403AndChangesNothing()
        {
            await using RefreshTokenCookieTestApp host = await RefreshTokenCookieTestApp.StartAsync();
            string token = await host.StartSessionAsync();

            using HttpResponseMessage response = await host.PostAsync(RefreshTokenCookieTestApp.OwnRefreshPath, origin: "https://evil.example.com", refreshTokenCookie: token);

            Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.AreEqual(0, RefreshTokenCookieTestApp.SetCookieHeaders(response).Length);
            Assert.IsNull(host.Store.Tokens[SecureToken.Hash(token)].ConsumedAt);
        }

        [TestMethod]
        public async Task OwnRefresh_NoCookie_Answers400AndClearsTheCookie()
        {
            await using RefreshTokenCookieTestApp host = await RefreshTokenCookieTestApp.StartAsync();

            using HttpResponseMessage response = await host.PostAsync(RefreshTokenCookieTestApp.OwnRefreshPath);

            Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
            CollectionAssert.AreEqual(new[] { ClearedRefreshCookie }, RefreshTokenCookieTestApp.SetCookieHeaders(response));
        }

        [TestMethod]
        public async Task OwnLogout_LogoutWithRefreshTokenCookie_RevokesTheFamilyAndClearsTheCookie()
        {
            await using RefreshTokenCookieTestApp host = await RefreshTokenCookieTestApp.StartAsync();
            string token = await host.StartSessionAsync();
            string familyId = host.Store.Tokens[SecureToken.Hash(token)].FamilyId;

            using HttpResponseMessage response = await host.PostAsync(RefreshTokenCookieTestApp.OwnLogoutPath, refreshTokenCookie: token);

            Assert.AreEqual(HttpStatusCode.NoContent, response.StatusCode);
            CollectionAssert.AreEqual(new[] { ClearedRefreshCookie }, RefreshTokenCookieTestApp.SetCookieHeaders(response));
            CollectionAssert.AreEqual(new[] { familyId }, host.Store.InvalidatedFamilyIds.ToArray());
        }

        [TestMethod]
        public async Task CookieRoutes_AuditLoggerRegistered_HooksFireOnlyForRequestsThatReachTheService()
        {
            RecordingAuditLogger auditLogger = new RecordingAuditLogger();
            await using RefreshTokenCookieTestApp host = await RefreshTokenCookieTestApp.StartAsync(auditLogger: auditLogger);

            using HttpResponseMessage login = await host.PostAsync(Login, json: RefreshTokenCookieTestApp.LoginBody);
            string token = RefreshTokenCookieTestApp.RefreshTokenCookieValue(login)!;
            using HttpResponseMessage refusedRefresh = await host.PostAsync(Refresh, origin: "https://evil.example.com", refreshTokenCookie: token);
            using HttpResponseMessage noCookieRefresh = await host.PostAsync(Refresh);
            using HttpResponseMessage refresh = await host.PostAsync(Refresh, refreshTokenCookie: token);
            string newToken = RefreshTokenCookieTestApp.RefreshTokenCookieValue(refresh)!;
            using HttpResponseMessage refusedLogout = await host.PostAsync(Logout, origin: "https://evil.example.com", refreshTokenCookie: newToken);
            using HttpResponseMessage logout = await host.PostAsync(Logout, refreshTokenCookie: newToken);

            Assert.AreEqual(HttpStatusCode.OK, login.StatusCode);
            Assert.AreEqual(HttpStatusCode.OK, refresh.StatusCode);
            Assert.AreEqual(1, auditLogger.LoginCalls.Count);
            Assert.IsTrue(auditLogger.LoginCalls[0].Result.Success);
            Assert.AreEqual(1, auditLogger.RefreshCalls.Count);
            Assert.IsTrue(auditLogger.RefreshCalls[0].Result.Success);
            Assert.AreEqual(1, auditLogger.LogoutCalls.Count);
            Assert.IsTrue(auditLogger.LogoutCalls[0].Result.WasKnown);
        }

        [TestMethod]
        public async Task AddRefreshTokenCookieEndpoints_MetadataOnABuilder_ReachesOnlyThatEndpoint()
        {
            Dictionary<string, RouteHandlerBuilder> byEndpoint = new Dictionary<string, RouteHandlerBuilder>();
            await using RefreshTokenCookieTestApp host = await RefreshTokenCookieTestApp.StartAsync(configureCookieEndpoints: endpoints =>
            {
                byEndpoint["POST " + Login] = endpoints.Login ?? throw new AssertFailedException("The sign-in was not mapped.");
                byEndpoint["POST " + Refresh] = endpoints.Refresh;
                byEndpoint["POST " + Logout] = endpoints.Logout;
                EndpointBuilderMarks.Mark(byEndpoint);
            });

            EndpointBuilderMarks.AssertEachReachesOnlyItsEndpoint(host.App.Services, byEndpoint.Keys);
        }

        [TestMethod]
        public async Task CookieLoginAndRefresh_AccessTokenCookieOn_SetItAlongsideTheRefreshTokenCookie()
        {
            await using RefreshTokenCookieTestApp host = await RefreshTokenCookieTestApp.StartAsync(cookieTokenPaths: ["/files"]);
            string refreshToken = await host.StartSessionAsync();

            using HttpResponseMessage login = await host.PostAsync(Login, json: RefreshTokenCookieTestApp.LoginBody);
            using HttpResponseMessage refresh = await host.PostAsync(Refresh, refreshTokenCookie: refreshToken);

            foreach (HttpResponseMessage issued in new[] { login, refresh })
            {
                Assert.AreEqual(HttpStatusCode.OK, issued.StatusCode);
                string accessToken = await ReadPropertyAsync(issued, "token");
                CollectionAssert.Contains(
                    RefreshTokenCookieTestApp.SetCookieHeaders(issued).Select(cookie => cookie.Split(';')[0]).ToArray(),
                    $"__Secure-access_token={accessToken}");
            }
        }

        [TestMethod]
        public async Task CookieFailedRefreshAndLogout_AccessTokenCookieOn_ClearItAlongsideTheRefreshTokenCookie()
        {
            await using RefreshTokenCookieTestApp host = await RefreshTokenCookieTestApp.StartAsync(cookieTokenPaths: ["/files"]);
            string refreshToken = await host.StartSessionAsync();

            using HttpResponseMessage failedRefresh = await host.PostAsync(Refresh, refreshTokenCookie: "unknown-refresh-token");
            using HttpResponseMessage logout = await host.PostAsync(Logout, refreshTokenCookie: refreshToken);

            Assert.AreEqual(HttpStatusCode.Unauthorized, failedRefresh.StatusCode);
            Assert.AreEqual(HttpStatusCode.NoContent, logout.StatusCode);
            foreach (HttpResponseMessage ended in new[] { failedRefresh, logout })
            {
                CollectionAssert.AreEquivalent(new[] { ClearedRefreshCookie, ClearedAccessCookie }, RefreshTokenCookieTestApp.SetCookieHeaders(ended));
            }
        }

        [TestMethod]
        public async Task BodyRoutes_RefreshTokenCookieOn_StillAnswerWithTheRefreshTokenAndSetNoRefreshTokenCookie()
        {
            await using RefreshTokenCookieTestApp host = await RefreshTokenCookieTestApp.StartAsync();
            string token = await host.StartSessionAsync();

            using HttpResponseMessage login = await host.PostAsync("/api/auth/login", origin: null, json: RefreshTokenCookieTestApp.LoginBody);
            using HttpResponseMessage refresh = await host.Client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(token));
            using HttpResponseMessage provider = await host.PostAsync(RefreshTokenCookieTestApp.ProviderBodyPath, origin: null);

            foreach (HttpResponseMessage response in new[] { login, refresh, provider })
            {
                Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
                Assert.AreEqual(0, RefreshTokenCookieTestApp.SetCookieHeaders(response).Length);
                AuthResponse body = AuthResponse.FromJson(await response.Content.ReadAsStringAsync());
                Assert.IsFalse(string.IsNullOrEmpty(body.RefreshToken));
            }
        }

        [TestMethod]
        public async Task BodyRefresh_TokenFromTheCookieRoutes_RotatesAsAnyOther()
        {
            // The two transports share one service, so a session started in one can be refreshed in the other.
            await using RefreshTokenCookieTestApp host = await RefreshTokenCookieTestApp.StartAsync();
            using HttpResponseMessage login = await host.PostAsync(Login, json: RefreshTokenCookieTestApp.LoginBody);
            Assert.AreEqual(HttpStatusCode.OK, login.StatusCode);

            using HttpResponseMessage refresh = await host.Client.PostAsJsonAsync(
                "/api/auth/refresh", new RefreshRequest(RefreshTokenCookieTestApp.RefreshTokenCookieValue(login)!));

            Assert.AreEqual(HttpStatusCode.OK, refresh.StatusCode);
        }

        /// <summary>
        /// Asserts the response sets exactly one refresh-token cookie, with every attribute and a lifetime of a fresh
        /// token's, and returns its value.
        /// </summary>
        private static string AssertFreshRefreshCookie(HttpResponseMessage response)
        {
            string cookie = RefreshTokenCookieTestApp.SetCookieHeaders(response)
                .Single(header => header.StartsWith("__Secure-refresh_token=", StringComparison.Ordinal));
            string value = RefreshTokenCookieTestApp.RefreshTokenCookieValue(response)!;

            Assert.IsFalse(string.IsNullOrEmpty(value));
            Assert.AreEqual($"__Secure-refresh_token={value}{RefreshTokenCookieProviderSupport.FreshCookieAttributes}", cookie);
            return value;
        }

        /// <summary>
        /// The brute-force delay with no free failures and a one-second step, so one counted failure is told apart
        /// from none well clear of timer overshoot.
        /// </summary>
        private static void SlowAfterOneFailure(ProgressiveDelayOptions options)
        {
            options.FreeFailures = 0;
            options.DelayIncrement = TimeSpan.FromSeconds(1);
            options.MaxDelay = TimeSpan.FromSeconds(1);
        }

        private static async Task<TimeSpan> TimeAsync(Func<Task<HttpResponseMessage>> send)
        {
            Stopwatch stopwatch = Stopwatch.StartNew();
            using HttpResponseMessage response = await send();
            return stopwatch.Elapsed;
        }

        /// <summary>
        /// Asserts the body is a <see cref="BrowserSessionResponse"/>: the access token and its expiry, and nothing else.
        /// </summary>
        private static async Task AssertBrowserBodyAsync(HttpResponseMessage response)
        {
            using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            CollectionAssert.AreEquivalent(
                new[] { "token", "expiresAt" },
                document.RootElement.EnumerateObject().Select(property => property.Name).ToArray());
            Assert.IsFalse(string.IsNullOrEmpty(document.RootElement.GetProperty("token").GetString()));
        }

        private static async Task<string> ReadPropertyAsync(HttpResponseMessage response, string name)
        {
            using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return document.RootElement.GetProperty(name).GetString() ?? "";
        }
    }
}
