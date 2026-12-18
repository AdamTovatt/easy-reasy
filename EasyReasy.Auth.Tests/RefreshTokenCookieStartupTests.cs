using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace EasyReasy.Auth.Tests
{
    /// <summary>
    /// The refresh-token cookie's checks before any request: <see cref="EasyReasyAuthOptions.RefreshTokenCookie"/> when
    /// <c>AddEasyReasyAuth</c> is called, <see cref="AuthApplicationBuilderExtensions.AddRefreshTokenCookieEndpoints"/>
    /// when it maps, and the mapped endpoints when the application starts.
    /// </summary>
    [TestClass]
    public class RefreshTokenCookieStartupTests
    {
        private const string Secret = RefreshTokenCookieTestApp.Secret;
        private const string AllowedOrigin = RefreshTokenCookieProviderSupport.AllowedOrigin;

        [TestMethod]
        [DataRow("https://app.example.com")]
        [DataRow("https://app.example.com:8443")]
        [DataRow("http://localhost:5173")]
        [DataRow("http://[::1]:5173")]
        [DataRow("HTTPS://APP.EXAMPLE.COM")]
        [DataRow("https://bücher.example")]
        [DataRow("https://xn--bcher-kva.example")]
        public void AddEasyReasyAuth_ValidOrigin_Succeeds(string origin)
        {
            AddEasyReasyAuth(new RefreshTokenCookieOptions { Path = "/api/auth/session", AllowedOrigins = [origin] });
        }

        [TestMethod]
        [DataRow("https://app.example.com/")]
        [DataRow("https://app.example.com/app")]
        [DataRow("https://app.example.com?x=1")]
        [DataRow("https://app.example.com:443")]
        [DataRow("http://localhost:80")]
        [DataRow("https://user@app.example.com")]
        [DataRow("ftp://app.example.com")]
        [DataRow("app.example.com")]
        [DataRow("*")]
        [DataRow("null")]
        [DataRow("")]
        public void AddEasyReasyAuth_OriginABrowserNeverSends_ThrowsNamingIt(string origin)
        {
            ArgumentException exception = Assert.ThrowsException<ArgumentException>(() =>
                AddEasyReasyAuth(new RefreshTokenCookieOptions { Path = "/api/auth/session", AllowedOrigins = [AllowedOrigin, origin] }));

            StringAssert.Contains(exception.Message, $"\"{origin}\"");
            Assert.AreEqual(nameof(EasyReasyAuthOptions.RefreshTokenCookie), exception.ParamName);
        }

        [TestMethod]
        public void AddEasyReasyAuth_NoOrigins_ThrowsNamingAllowedOrigins()
        {
            ArgumentException exception = Assert.ThrowsException<ArgumentException>(() =>
                AddEasyReasyAuth(new RefreshTokenCookieOptions { Path = "/api/auth/session", AllowedOrigins = [] }));

            StringAssert.Contains(exception.Message, nameof(RefreshTokenCookieOptions.AllowedOrigins));
        }

        [TestMethod]
        [DataRow("api/auth/session")]
        [DataRow("/api/auth/session/")]
        [DataRow("/")]
        [DataRow("")]
        public void AddEasyReasyAuth_PathThatNeverMatches_Throws(string path)
        {
            ArgumentException exception = Assert.ThrowsException<ArgumentException>(() =>
                AddEasyReasyAuth(new RefreshTokenCookieOptions { Path = path, AllowedOrigins = [AllowedOrigin] }));

            Assert.AreEqual(nameof(EasyReasyAuthOptions.RefreshTokenCookie), exception.ParamName);
        }

        [TestMethod]
        public async Task Start_CookieRoutesBesideTheBodyRoutes_Succeeds()
        {
            await using WebApplication app = Build("/api/auth/session", storeRegistered: true);
            app.AddAuthEndpoints(allowRefresh: true, allowLogout: true);
            app.AddRefreshTokenCookieEndpoints();

            await app.StartAsync();
        }

        [TestMethod]
        [DataRow("/api/auth", "/api/auth/login")]
        [DataRow("/api", "/api/auth/apikey")]
        [DataRow("/api/auth/refresh", "/api/auth/refresh")]
        [DataRow("/API/AUTH/LOGOUT/session", "/api/auth/logout")]
        public async Task Start_PathOverlapsALibraryRoute_FailsNamingTheRoute(string path, string route)
        {
            await using WebApplication app = Build(path, storeRegistered: true);
            app.AddAuthEndpoints(allowRefresh: true, allowLogout: true);

            InvalidOperationException exception = await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => app.StartAsync());

            StringAssert.Contains(exception.Message, $"\"{route}\"");
            StringAssert.Contains(exception.Message, $"\"{path}\"");
        }

        [TestMethod]
        [DataRow("/oauth/token/session", "/oauth/token")]
        [DataRow("/oauth/authorize/requests/session", "/oauth/authorize/requests/{request}")]
        public async Task Start_PathOverlapsAnOAuthServerRoute_FailsNamingTheRoute(string path, string route)
        {
            // Both of the OAuth server's groups are the library's; the consent routes' literal part ends before {request}.
            WebApplicationBuilder builder = CreateBuilder(path);
            builder.Services.AddEasyReasyOAuthServer<InMemoryOAuthServerStore, FakeOAuthGrantHandler>(HostedOAuthServer.TestOptions());
            await using WebApplication app = builder.Build();
            app.AddOAuthServerEndpoints();

            InvalidOperationException exception = await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => app.StartAsync());

            StringAssert.Contains(exception.Message, $"\"{route}\"");
        }

        [TestMethod]
        public async Task Start_SeveralProblems_FailsNamingEachInOneException()
        {
            await using WebApplication app = Build("/api/auth", storeRegistered: false);
            app.AddAuthEndpoints(allowRefresh: true, allowLogout: true);
            app.MapPost("/api/auth/provider-browser", () => Results.NoContent()).WithRefreshTokenCookie();

            InvalidOperationException exception = await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => app.StartAsync());

            string[] problems = exception.Message.Split('\n');
            Assert.AreEqual(5, problems.Length, exception.Message);
            foreach (string route in new[] { "/api/auth/apikey", "/api/auth/login", "/api/auth/refresh", "/api/auth/logout" })
            {
                Assert.AreEqual(1, problems.Count(problem => problem.Contains($"\"{route}\"")), route);
            }

            Assert.AreEqual(1, problems.Count(problem => problem.Contains(nameof(IRefreshTokenStore))), exception.Message);
        }

        [TestMethod]
        public async Task Start_ApplicationsOwnEndpointUnderThePath_Succeeds()
        {
            // An application's own refresh on the helpers must sit under the path, so only the library's routes are checked.
            await using WebApplication app = Build("/api/auth/session", storeRegistered: true);
            app.AddRefreshTokenCookieEndpoints();
            app.MapPost("/api/auth/session/own-refresh", () => Results.NoContent());

            await app.StartAsync();
        }

        [TestMethod]
        public async Task Start_EndpointMarkedButOptionUnset_FailsNamingTheOption()
        {
            await using WebApplication app = Build(path: null, storeRegistered: true);
            app.MapPost("/api/auth/provider", () => Results.NoContent()).WithRefreshTokenCookie();

            InvalidOperationException exception = await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => app.StartAsync());

            StringAssert.Contains(exception.Message, "\"/api/auth/provider\"");
            StringAssert.Contains(exception.Message, nameof(EasyReasyAuthOptions.RefreshTokenCookie));
        }

        [TestMethod]
        public async Task Start_EndpointMarkedButNoStore_FailsNamingTheStore()
        {
            await using WebApplication app = Build("/api/auth/session", storeRegistered: false);
            app.MapPost("/api/auth/provider", () => Results.NoContent()).WithRefreshTokenCookie();

            InvalidOperationException exception = await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => app.StartAsync());

            StringAssert.Contains(exception.Message, nameof(IRefreshTokenStore));
        }

        [TestMethod]
        public async Task Start_OptionUnsetAndNothingMarked_Succeeds()
        {
            await using WebApplication app = Build(path: null, storeRegistered: false);
            app.AddAuthEndpoints(allowRefresh: true, allowLogout: true);

            await app.StartAsync();
        }

        [TestMethod]
        public async Task AddRefreshTokenCookieEndpoints_OptionUnset_ThrowsNamingTheOption()
        {
            await using WebApplication app = Build(path: null, storeRegistered: true);

            InvalidOperationException exception = Assert.ThrowsException<InvalidOperationException>(() => app.AddRefreshTokenCookieEndpoints());

            StringAssert.Contains(exception.Message, nameof(EasyReasyAuthOptions.RefreshTokenCookie));
        }

        [TestMethod]
        public async Task AddRefreshTokenCookieEndpoints_ServicesMissing_ThrowsNamingEach()
        {
            WebApplicationBuilder builder = CreateBuilder("/api/auth/session");
            await using WebApplication app = builder.Build();

            InvalidOperationException exception = Assert.ThrowsException<InvalidOperationException>(() => app.AddRefreshTokenCookieEndpoints());

            StringAssert.Contains(exception.Message, nameof(IRefreshTokenService));
            StringAssert.Contains(exception.Message, nameof(IAuthRequestValidationService));
        }

        [TestMethod]
        public async Task Start_CookieEndpointsWithoutStore_FailsNamingTheStoreOnce()
        {
            await using WebApplication app = Build("/api/auth/session", storeRegistered: false);
            app.AddRefreshTokenCookieEndpoints();

            InvalidOperationException exception = await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => app.StartAsync());

            Assert.AreEqual(1, exception.Message.Split('\n').Length, exception.Message);
            StringAssert.Contains(exception.Message, nameof(IRefreshTokenStore));
        }

        [TestMethod]
        public async Task Start_CookieEndpointsWithoutSignInOrStore_FailsNamingTheStore()
        {
            // Without the sign-in no route is marked for the cookie, yet the refresh may read the expiry from the store.
            await using WebApplication app = Build("/api/auth/session", storeRegistered: false);
            app.AddRefreshTokenCookieEndpoints(allowUsernamePassword: false);

            InvalidOperationException exception = await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => app.StartAsync());

            StringAssert.Contains(exception.Message, nameof(IRefreshTokenStore));
        }

        [TestMethod]
        public async Task AddRefreshTokenCookieEndpoints_WithoutSignIn_NeedsNoValidationService()
        {
            WebApplicationBuilder builder = CreateBuilder("/api/auth/session");
            builder.Services.AddSingleton<IRefreshTokenStore>(new FakeRefreshTokenStore());
            builder.Services.AddSingleton<IRefreshTokenService>(provider => new RefreshTokenService(provider.GetRequiredService<IRefreshTokenStore>()));
            await using WebApplication app = builder.Build();

            RefreshTokenCookieEndpoints endpoints = app.AddRefreshTokenCookieEndpoints(allowUsernamePassword: false);

            Assert.IsNull(endpoints.Login);
            await app.StartAsync();
        }

        private static void AddEasyReasyAuth(RefreshTokenCookieOptions refreshTokenCookie)
        {
            new ServiceCollection().AddEasyReasyAuth(Secret, options => options.RefreshTokenCookie = refreshTokenCookie);
        }

        private static WebApplication Build(string? path, bool storeRegistered)
        {
            WebApplicationBuilder builder = CreateBuilder(path);
            builder.Services.AddSingleton<IAuthRequestValidationService>(new StubValidationService(succeed: true));

            if (storeRegistered)
            {
                builder.Services.AddSingleton<IRefreshTokenStore>(new FakeRefreshTokenStore());
            }

            builder.Services.AddSingleton<IRefreshTokenService>(new InertRefreshTokenService());
            return builder.Build();
        }

        private static WebApplicationBuilder CreateBuilder(string? path)
        {
            WebApplicationBuilder builder = WebApplication.CreateBuilder();
            builder.WebHost.UseTestServer();
            builder.Logging.ClearProviders();
            builder.Services.AddEasyReasyAuth(Secret, options =>
                options.RefreshTokenCookie = path is null ? null : new RefreshTokenCookieOptions { Path = path, AllowedOrigins = [AllowedOrigin] });
            return builder;
        }
    }
}
