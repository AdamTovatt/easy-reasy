using System.Net;
using static EasyReasy.Auth.Tests.RefreshTokenCookieProviderSupport;

namespace EasyReasy.Auth.Tests
{
    /// <summary>
    /// Proves <see cref="RefreshClaimsContext.FamilyId"/> reaches the resolver on each HTTP refresh path: the body
    /// route, the mapped cookie refresh and the cookie helper on an endpoint of the application's own, and that a
    /// resolver refusing on it leaves the token unspent there. Each test runs a family-keyed idle check over two
    /// sessions, one of them idle. A direct <see cref="IRefreshTokenService.RefreshAsync"/> is covered by
    /// <see cref="RefreshTokenServiceClaimsResolverTests"/>.
    /// </summary>
    [TestClass]
    public class RefreshClaimsResolverFamilyIdTests
    {
        private const string BodyRefreshPath = "/api/auth/refresh";
        private const string CookieRefreshPath = SessionPath + "/refresh";

        public enum Transport
        {
            Body,
            Cookie,
        }

        [TestMethod]
        [DataRow(BodyRefreshPath, Transport.Body)]
        [DataRow(CookieRefreshPath, Transport.Cookie)]
        [DataRow(RefreshTokenCookieTestApp.OwnRefreshPath, Transport.Cookie)]
        public async Task Refresh_OverHttp_GivesTheResolverEachTokensFamily(string path, Transport transport)
        {
            await using IdleSessionsHost host = await IdleSessionsHost.StartAsync();

            using HttpResponseMessage active = await RefreshAsync(host.App, path, transport, host.ActiveToken);
            using HttpResponseMessage idle = await RefreshAsync(host.App, path, transport, host.IdleToken);

            CollectionAssert.AreEqual(new[] { host.ActiveFamily, host.IdleFamily }, host.Resolver.Calls.Select(context => context.FamilyId).ToArray());
        }

        [TestMethod]
        [DataRow(BodyRefreshPath, Transport.Body)]
        [DataRow(CookieRefreshPath, Transport.Cookie)]
        [DataRow(RefreshTokenCookieTestApp.OwnRefreshPath, Transport.Cookie)]
        public async Task Refresh_OverHttpResolverRefusesTheFamily_Answers401AndLeavesTheTokenUnspent(string path, Transport transport)
        {
            await using IdleSessionsHost host = await IdleSessionsHost.StartAsync();

            using HttpResponseMessage active = await RefreshAsync(host.App, path, transport, host.ActiveToken);
            using HttpResponseMessage idle = await RefreshAsync(host.App, path, transport, host.IdleToken);

            Assert.AreEqual(HttpStatusCode.OK, active.StatusCode);
            Assert.AreEqual(HttpStatusCode.Unauthorized, idle.StatusCode);
            Assert.IsNotNull(host.App.Store.Tokens[SecureToken.Hash(host.ActiveToken)].ConsumedAt);
            Assert.IsNull(host.App.Store.Tokens[SecureToken.Hash(host.IdleToken)].ConsumedAt);
            CollectionAssert.DoesNotContain(host.App.Store.InvalidatedFamilyIds.ToList(), host.IdleFamily);
        }

        private static Task<HttpResponseMessage> RefreshAsync(RefreshTokenCookieTestApp app, string path, Transport transport, string refreshToken)
        {
            return transport == Transport.Body
                ? app.PostAsync(path, json: new RefreshRequest(refreshToken).ToJson())
                : app.PostAsync(path, refreshTokenCookie: refreshToken);
        }

        /// <summary>
        /// A cookie test app whose resolver refuses the families the application has recorded as idle, as an idle
        /// timeout keyed by family does, with two sessions started: one active and one idle.
        /// </summary>
        private sealed class IdleSessionsHost : IAsyncDisposable
        {
            private IdleSessionsHost(RefreshTokenCookieTestApp app, FakeRefreshClaimsResolver resolver, string activeToken, string idleToken)
            {
                App = app;
                Resolver = resolver;
                ActiveToken = activeToken;
                IdleToken = idleToken;
                ActiveFamily = app.Store.Tokens[SecureToken.Hash(activeToken)].FamilyId;
                IdleFamily = app.Store.Tokens[SecureToken.Hash(idleToken)].FamilyId;
            }

            public RefreshTokenCookieTestApp App { get; }

            public FakeRefreshClaimsResolver Resolver { get; }

            public string ActiveToken { get; }

            public string IdleToken { get; }

            public string ActiveFamily { get; }

            public string IdleFamily { get; }

            public static async Task<IdleSessionsHost> StartAsync()
            {
                HashSet<string> idleFamilies = new HashSet<string>();
                FakeRefreshClaimsResolver resolver = new FakeRefreshClaimsResolver(context => idleFamilies.Contains(context.FamilyId)
                    ? RefreshClaimsDecision.Deny()
                    : RefreshClaimsDecision.Allow(context.StoredClaims, context.StoredRoles));
                RefreshTokenCookieTestApp app = await RefreshTokenCookieTestApp.StartAsync(claimsResolver: resolver);
                string activeToken = await app.StartSessionAsync();
                string idleToken = await app.StartSessionAsync();
                IdleSessionsHost host = new IdleSessionsHost(app, resolver, activeToken, idleToken);
                idleFamilies.Add(host.IdleFamily);
                return host;
            }

            public ValueTask DisposeAsync()
            {
                return App.DisposeAsync();
            }
        }
    }
}
