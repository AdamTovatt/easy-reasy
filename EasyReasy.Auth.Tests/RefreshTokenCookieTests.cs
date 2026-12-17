using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;
using Microsoft.Net.Http.Headers;

namespace EasyReasy.Auth.Tests
{
    /// <summary>
    /// The <c>__Secure-refresh_token</c> cookie on its own: each attribute it is written with, the read's refusal of
    /// anything but a <c>POST</c> from an allowed origin, and the <see cref="HttpContextExtensions"/> helpers' rules,
    /// asserting the exact <c>Set-Cookie</c> headers.
    /// </summary>
    [TestClass]
    public class RefreshTokenCookieTests
    {
        private const string Secret = RefreshTokenCookieTestApp.Secret;
        private const string SessionPath = RefreshTokenCookieProviderSupport.SessionPath;
        private const string AllowedOrigin = RefreshTokenCookieProviderSupport.AllowedOrigin;
        private static readonly DateTimeOffset Now = RefreshTokenCookieProviderSupport.Now;

        [TestMethod]
        public async Task SetRefreshTokenCookieAsync_Session_WritesEveryAttributeWithPathBaseAndMaxAgeToTheExpiry()
        {
            using ServiceProvider services = BuildServices(storeRegistered: false);
            DefaultHttpContext context = CreatePostFromAllowedOrigin(services, pathBase: "/app");

            await context.SetRefreshTokenCookieAsync(CreateSession("refresh-1", Now.AddHours(2)));

            Assert.AreEqual(
                "__Secure-refresh_token=refresh-1; max-age=7200; path=/app/api/auth/session; secure; samesite=strict; httponly",
                SetCookieHeaders(context).Single());
        }

        [TestMethod]
        public async Task SetRefreshTokenCookieAsync_ExpiryAlreadyPassed_MaxAgeIsZero()
        {
            using ServiceProvider services = BuildServices(storeRegistered: false);
            DefaultHttpContext context = CreatePostFromAllowedOrigin(services, pathBase: "");

            await context.SetRefreshTokenCookieAsync(CreateSession("refresh-1", Now.AddSeconds(-30)));

            StringAssert.StartsWith(SetCookieHeaders(context).Single(), "__Secure-refresh_token=refresh-1; max-age=0;");
        }

        [TestMethod]
        public async Task SetRefreshTokenCookieAsync_Session_ReturnsTheAccessTokenAndMarksTheRequest()
        {
            using ServiceProvider services = BuildServices(storeRegistered: false);
            DefaultHttpContext context = CreatePostFromAllowedOrigin(services, pathBase: "");

            BrowserSessionResponse body = await context.SetRefreshTokenCookieAsync(CreateSession("refresh-1", Now.AddHours(2)));

            Assert.AreEqual("access-1", body.Token);
            Assert.AreEqual("2026-03-01T13:00:00Z", body.ExpiresAt);
            Assert.IsTrue(context.HasAuthenticationSucceeded());
        }

        [TestMethod]
        public async Task SetRefreshTokenCookieAsync_ExpiryNotGiven_ReadsItFromTheStore()
        {
            FakeRefreshTokenStore store = new FakeRefreshTokenStore();
            await store.StoreAsync(new StoredRefreshToken
            {
                TokenHash = SecureToken.Hash("refresh-1"),
                Subject = "alice",
                AuthType = "user",
                FamilyId = "family-1",
                CreatedAt = Now.UtcDateTime,
                ExpiresAt = Now.AddMinutes(10).UtcDateTime,
            });
            using ServiceProvider services = BuildServices(storeRegistered: true, store);
            DefaultHttpContext context = CreatePostFromAllowedOrigin(services, pathBase: "");
            SessionStartResult session = new SessionStartResult { AuthResponse = new AuthResponse("access-1", "x", "refresh-1"), FamilyId = "family-1" };

            await context.SetRefreshTokenCookieAsync(session);

            StringAssert.StartsWith(SetCookieHeaders(context).Single(), "__Secure-refresh_token=refresh-1; max-age=600;");
        }

        [TestMethod]
        public async Task SetRefreshTokenCookieAsync_ExpiryNotGivenAndTokenNotStored_ThrowsAndWritesNothing()
        {
            using ServiceProvider services = BuildServices(storeRegistered: true);
            DefaultHttpContext context = CreatePostFromAllowedOrigin(services, pathBase: "");
            SessionStartResult session = new SessionStartResult { AuthResponse = new AuthResponse("access-1", "x", "refresh-1"), FamilyId = "family-1" };

            InvalidOperationException exception = await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => context.SetRefreshTokenCookieAsync(session));

            StringAssert.Contains(exception.Message, "not in the refresh token store");
            Assert.AreEqual(0, SetCookieHeaders(context).Length);
        }

        [TestMethod]
        public async Task SetRefreshTokenCookieAsync_ExpiryNotGivenAndNoStoreRegistered_ThrowsNamingTheStoreAndWritesNothing()
        {
            using ServiceProvider services = BuildServices(storeRegistered: false);
            DefaultHttpContext context = CreatePostFromAllowedOrigin(services, pathBase: "");
            SessionStartResult session = new SessionStartResult { AuthResponse = new AuthResponse("access-1", "x", "refresh-1"), FamilyId = "family-1" };

            InvalidOperationException exception = await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => context.SetRefreshTokenCookieAsync(session));

            StringAssert.Contains(exception.Message, nameof(IRefreshTokenStore));
            Assert.AreEqual(0, SetCookieHeaders(context).Length);
        }

        [TestMethod]
        public async Task SetRefreshTokenCookieAsync_RefreshResult_WritesTheNewToken()
        {
            using ServiceProvider services = BuildServices(storeRegistered: false);
            DefaultHttpContext context = CreatePostFromAllowedOrigin(services, pathBase: "");
            RefreshResult result = RefreshResult.Succeeded(new AuthResponse("access-2", "x", "refresh-2"), "refresh-2", Now.AddHours(1).UtcDateTime);

            BrowserSessionResponse body = await context.SetRefreshTokenCookieAsync(result);

            Assert.AreEqual("access-2", body.Token);
            StringAssert.StartsWith(SetCookieHeaders(context).Single(), "__Secure-refresh_token=refresh-2; max-age=3600;");
        }

        [TestMethod]
        public async Task SetRefreshTokenCookieAsync_FailedRefreshResult_ThrowsArgumentException()
        {
            using ServiceProvider services = BuildServices(storeRegistered: false);
            DefaultHttpContext context = CreatePostFromAllowedOrigin(services, pathBase: "");

            await Assert.ThrowsExceptionAsync<ArgumentException>(() => context.SetRefreshTokenCookieAsync(RefreshResult.Failed(RefreshFailureReason.TokenNotFound)));
            Assert.AreEqual(0, SetCookieHeaders(context).Length);
        }

        [TestMethod]
        public async Task SetRefreshTokenCookieAsync_OptionUnset_ThrowsNamingTheHelperAndTheOption()
        {
            using ServiceProvider services = BuildServicesWithoutTheOption();
            DefaultHttpContext context = CreatePostFromAllowedOrigin(services, pathBase: "");

            InvalidOperationException exception = await Assert.ThrowsExceptionAsync<InvalidOperationException>(
                () => context.SetRefreshTokenCookieAsync(CreateSession("refresh-1", Now.AddHours(1))));

            StringAssert.StartsWith(exception.Message, nameof(RefreshTokenCookieHttpContextExtensions.SetRefreshTokenCookieAsync));
            StringAssert.Contains(exception.Message, RefreshTokenCookie.OptionName);
        }

        [TestMethod]
        public async Task RefreshWithRefreshTokenCookieAsync_OptionUnset_ThrowsNamingTheHelperAndTheOption()
        {
            using ServiceProvider services = BuildServicesWithoutTheOption();
            DefaultHttpContext context = CreatePostFromAllowedOrigin(services, pathBase: "");

            InvalidOperationException exception = await Assert.ThrowsExceptionAsync<InvalidOperationException>(
                () => context.RefreshWithRefreshTokenCookieAsync(services.GetRequiredService<IJwtTokenService>()));

            StringAssert.StartsWith(exception.Message, nameof(RefreshTokenCookieHttpContextExtensions.RefreshWithRefreshTokenCookieAsync));
            StringAssert.Contains(exception.Message, RefreshTokenCookie.OptionName);
        }

        [TestMethod]
        public async Task LogoutWithRefreshTokenCookieAsync_OptionUnset_ThrowsNamingTheHelperAndTheOption()
        {
            using ServiceProvider services = BuildServicesWithoutTheOption();
            DefaultHttpContext context = CreatePostFromAllowedOrigin(services, pathBase: "");

            InvalidOperationException exception = await Assert.ThrowsExceptionAsync<InvalidOperationException>(
                () => context.LogoutWithRefreshTokenCookieAsync());

            StringAssert.StartsWith(exception.Message, nameof(RefreshTokenCookieHttpContextExtensions.LogoutWithRefreshTokenCookieAsync));
            StringAssert.Contains(exception.Message, RefreshTokenCookie.OptionName);
        }

        [TestMethod]
        public void IsRefreshTokenCookieEnabled_OptionUnsetOrNoServices_ReturnsFalse()
        {
            using ServiceProvider services = BuildServicesWithoutTheOption();

            Assert.IsFalse(CreatePostFromAllowedOrigin(services, pathBase: "").IsRefreshTokenCookieEnabled());
            Assert.IsFalse(new DefaultHttpContext().IsRefreshTokenCookieEnabled());
        }

        [TestMethod]
        public void IsRefreshTokenCookieEnabled_OptionSet_ReturnsTrue()
        {
            using ServiceProvider services = BuildServices(storeRegistered: false);

            Assert.IsTrue(CreatePostFromAllowedOrigin(services, pathBase: "").IsRefreshTokenCookieEnabled());
        }

        [TestMethod]
        public void CanSetRefreshTokenCookie_OptionUnset_ReturnsFalse()
        {
            using ServiceProvider services = BuildServicesWithoutTheOption();

            Assert.IsFalse(CreatePostFromAllowedOrigin(services, pathBase: "").CanSetRefreshTokenCookie());
        }

        [TestMethod]
        public void CanSetRefreshTokenCookie_NoServices_ReturnsFalse()
        {
            DefaultHttpContext context = new DefaultHttpContext();
            context.Request.Method = "POST";
            context.Request.Headers.Origin = AllowedOrigin;

            Assert.IsFalse(context.CanSetRefreshTokenCookie());
        }

        [TestMethod]
        public void CanSetRefreshTokenCookie_PostFromAnAllowedOrigin_ReturnsTrue()
        {
            using ServiceProvider services = BuildServices(storeRegistered: false);

            Assert.IsTrue(CreatePostFromAllowedOrigin(services, pathBase: "").CanSetRefreshTokenCookie());
        }

        [TestMethod]
        [DataRow("POST", null)]
        [DataRow("POST", "null")]
        [DataRow("POST", "https://evil.example.com")]
        [DataRow("POST", "https://sub.app.example.com")]
        [DataRow("POST", "http://app.example.com")]
        [DataRow("GET", AllowedOrigin)]
        public void CanSetRefreshTokenCookie_NotAPostFromAnAllowedOrigin_ReturnsFalse(string method, string? origin)
        {
            using ServiceProvider services = BuildServices(storeRegistered: false);
            DefaultHttpContext context = CreateContext(services,method, origin);

            Assert.IsFalse(context.CanSetRefreshTokenCookie());
        }

        [TestMethod]
        public void CanSetRefreshTokenCookie_TwoOriginHeaders_ReturnsFalse()
        {
            using ServiceProvider services = BuildServices(storeRegistered: false);
            DefaultHttpContext context = CreatePostFromAllowedOrigin(services, pathBase: "");
            context.Request.Headers.Origin = new StringValues([AllowedOrigin, AllowedOrigin]);

            Assert.IsFalse(context.CanSetRefreshTokenCookie());
        }

        [TestMethod]
        [DataRow("POST", null)]
        [DataRow("POST", "https://evil.example.com")]
        [DataRow("GET", AllowedOrigin)]
        public async Task SetRefreshTokenCookieAsync_SessionOnARequestTheCookieMayNotServe_ThrowsNamingTheCheckAndWritesNothing(string method, string? origin)
        {
            using ServiceProvider services = BuildServices(storeRegistered: false);
            DefaultHttpContext context = CreateContext(services,method, origin);

            InvalidOperationException exception = await Assert.ThrowsExceptionAsync<InvalidOperationException>(
                () => context.SetRefreshTokenCookieAsync(CreateSession("refresh-1", Now.AddHours(1))));

            StringAssert.Contains(exception.Message, nameof(RefreshTokenCookieOptions.AllowedOrigins));
            StringAssert.Contains(exception.Message, nameof(RefreshTokenCookieHttpContextExtensions.CanSetRefreshTokenCookie));
            Assert.AreEqual(0, SetCookieHeaders(context).Length);
            Assert.IsFalse(context.HasAuthenticationSucceeded());
        }

        [TestMethod]
        public async Task SetRefreshTokenCookieAsync_SessionWithoutARefreshTokenOnARequestTheCookieMayNotServe_ThrowsAndWritesNothing()
        {
            // A session without a refresh token would otherwise only expire the cookie, and set the access-token
            // cookie, for a page the cookie never serves.
            using ServiceProvider services = BuildServices(storeRegistered: false, cookieTokenPaths: ["/files"]);
            DefaultHttpContext context = CreateContext(services,"POST", "https://evil.example.com");
            SessionStartResult session = new SessionStartResult { AuthResponse = new AuthResponse("access-1", "x"), FamilyId = "family-1" };

            await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => context.SetRefreshTokenCookieAsync(session));

            Assert.AreEqual(0, SetCookieHeaders(context).Length);
        }

        [TestMethod]
        public async Task SetRefreshTokenCookieAsync_RefreshResultOnARequestTheCookieMayNotServe_ThrowsAndWritesNothing()
        {
            using ServiceProvider services = BuildServices(storeRegistered: false);
            DefaultHttpContext context = CreateContext(services,"POST", "https://evil.example.com");
            RefreshResult result = RefreshResult.Succeeded(new AuthResponse("access-2", "x", "refresh-2"), "refresh-2", Now.AddHours(1).UtcDateTime);

            await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => context.SetRefreshTokenCookieAsync(result));

            Assert.AreEqual(0, SetCookieHeaders(context).Length);
        }

        [TestMethod]
        public void Write_RequestTheCookieMayNotServe_ThrowsAndWritesNothing()
        {
            // The check lives in the cookie's own write, so no caller can set the cookie for such a request.
            DefaultHttpContext context = new DefaultHttpContext();
            context.Request.Method = "POST";
            context.Request.Headers.Origin = "https://evil.example.com";

            Assert.ThrowsException<InvalidOperationException>(
                () => CreateCookie().Write(context, "refresh-1", Now.AddHours(1), new FakeTimeProvider(Now)));

            Assert.AreEqual(0, SetCookieHeaders(context).Length);
        }

        [TestMethod]
        public void Clear_RequestTheCookieMayNotServe_ThrowsAndWritesNothing()
        {
            // Expiring the cookie for such a request would let another page end the session.
            DefaultHttpContext context = new DefaultHttpContext();
            context.Request.Method = "POST";
            context.Request.Headers.Origin = "https://evil.example.com";

            Assert.ThrowsException<InvalidOperationException>(() => CreateCookie().Clear(context));

            Assert.AreEqual(0, SetCookieHeaders(context).Length);
        }

        [TestMethod]
        public async Task RefreshWithRefreshTokenCookieAsync_EndpointOutsideThePath_ThrowsAndWritesNothing()
        {
            // The browser never sends the cookie there, so the helper would see every session as missing and its
            // expiring the cookie would end the real one.
            using ServiceProvider services = BuildServices(storeRegistered: true);
            DefaultHttpContext context = CreateTrustedRequestContext(services, "/api/auth/refresh");

            InvalidOperationException exception = await Assert.ThrowsExceptionAsync<InvalidOperationException>(
                () => context.RefreshWithRefreshTokenCookieAsync(services.GetRequiredService<IJwtTokenService>()));

            StringAssert.Contains(exception.Message, SessionPath);
            Assert.AreEqual(0, SetCookieHeaders(context).Length);
        }

        [TestMethod]
        public async Task LogoutWithRefreshTokenCookieAsync_EndpointOutsideThePath_ThrowsAndWritesNothing()
        {
            using ServiceProvider services = BuildServices(storeRegistered: true);
            DefaultHttpContext context = CreateTrustedRequestContext(services, "/api/auth/logout");

            InvalidOperationException exception = await Assert.ThrowsExceptionAsync<InvalidOperationException>(
                () => context.LogoutWithRefreshTokenCookieAsync());

            StringAssert.Contains(exception.Message, SessionPath);
            Assert.AreEqual(0, SetCookieHeaders(context).Length);
        }

        [TestMethod]
        public async Task SetRefreshTokenCookieAsync_EndpointOutsideThePath_WritesTheCookieOnItsPath()
        {
            // Writing is not reading: a sign-in may sit anywhere, since the cookie's Path attribute scopes it.
            using ServiceProvider services = BuildServices(storeRegistered: false);
            DefaultHttpContext context = CreatePostFromAllowedOrigin(services, pathBase: "");
            context.Request.Path = "/own/sign-in";

            await context.SetRefreshTokenCookieAsync(CreateSession("refresh-1", Now.AddHours(1)));

            StringAssert.Contains(SetCookieHeaders(context).Single(), "; path=/api/auth/session;");
        }

        [TestMethod]
        public void Clear_PostFromAnAllowedOrigin_ExpiresTheCookieOnItsPath()
        {
            DefaultHttpContext context = new DefaultHttpContext();
            context.Request.PathBase = "/app";
            context.Request.Method = "POST";
            context.Request.Headers.Origin = AllowedOrigin;

            CreateCookie().Clear(context);

            Assert.AreEqual(
                "__Secure-refresh_token=; max-age=0; path=/app/api/auth/session; secure; samesite=strict; httponly",
                SetCookieHeaders(context).Single());
        }

        [TestMethod]
        public void TryReadToken_PostFromAnAllowedOriginUnderThePath_ReturnsTheToken()
        {
            HttpRequest request = CreateRequest("POST", SessionPath + "/refresh", AllowedOrigin, "__Secure-refresh_token=refresh-1");

            Assert.IsTrue(CreateCookie().TryReadToken(request, out string? token));
            Assert.AreEqual("refresh-1", token);
        }

        [TestMethod]
        public void TryReadToken_OriginDiffersOnlyInCase_ReturnsTheToken()
        {
            HttpRequest request = CreateRequest("POST", SessionPath, "HTTPS://App.Example.com", "__Secure-refresh_token=refresh-1");

            Assert.IsTrue(CreateCookie().TryReadToken(request, out string? token));
            Assert.AreEqual("refresh-1", token);
        }

        [TestMethod]
        public void TryReadToken_ConfiguredOriginInMixedCase_ReturnsTheToken()
        {
            RefreshTokenCookie cookie = new RefreshTokenCookie(new RefreshTokenCookieOptions { Path = SessionPath, AllowedOrigins = ["HTTPS://APP.Example.COM"] });
            HttpRequest request = CreateRequest("POST", SessionPath, AllowedOrigin, "__Secure-refresh_token=refresh-1");

            Assert.IsTrue(cookie.TryReadToken(request, out string? token));
            Assert.AreEqual("refresh-1", token);
        }

        [TestMethod]
        [DataRow("https://bücher.example", "https://xn--bcher-kva.example")]
        [DataRow("https://xn--bcher-kva.example", "https://xn--bcher-kva.example")]
        [DataRow("https://BÜCHER.example:8443", "https://xn--bcher-kva.example:8443")]
        public void TryReadToken_ConfiguredHostInUnicodeOrAscii_ReadsTheAsciiFormABrowserSends(string configuredOrigin, string sentOrigin)
        {
            RefreshTokenCookie cookie = new RefreshTokenCookie(new RefreshTokenCookieOptions { Path = SessionPath, AllowedOrigins = [configuredOrigin] });
            HttpRequest request = CreateRequest("POST", SessionPath, sentOrigin, "__Secure-refresh_token=refresh-1");

            Assert.IsTrue(cookie.TryReadToken(request, out string? token));
            Assert.AreEqual("refresh-1", token);
        }

        [TestMethod]
        [DataRow("GET")]
        [DataRow("HEAD")]
        [DataRow("PUT")]
        [DataRow("DELETE")]
        [DataRow("PATCH")]
        [DataRow("OPTIONS")]
        public void TryReadToken_NotAPost_Refuses(string method)
        {
            HttpRequest request = CreateRequest(method, SessionPath + "/refresh", AllowedOrigin, "__Secure-refresh_token=refresh-1");

            Assert.IsFalse(CreateCookie().TryReadToken(request, out string? token));
            Assert.IsNull(token);
        }

        [TestMethod]
        [DataRow(null)]
        [DataRow("")]
        [DataRow("null")]
        [DataRow("https://evil.example.com")]
        [DataRow("https://app.example.com.evil.example")]
        [DataRow("https://sub.app.example.com")]
        [DataRow("http://app.example.com")]
        [DataRow("https://app.example.com:8443")]
        [DataRow("https://app.example.com/")]
        public void TryReadToken_OriginNotAllowed_Refuses(string? origin)
        {
            HttpRequest request = CreateRequest("POST", SessionPath + "/refresh", origin, "__Secure-refresh_token=refresh-1");

            Assert.IsFalse(CreateCookie().TryReadToken(request, out string? token));
            Assert.IsNull(token);
        }

        [TestMethod]
        public void TryReadToken_TwoOriginHeaders_Refuses()
        {
            HttpRequest request = CreateRequest("POST", SessionPath, origin: null, "__Secure-refresh_token=refresh-1");
            request.Headers.Origin = new StringValues([AllowedOrigin, AllowedOrigin]);

            Assert.IsFalse(CreateCookie().TryReadToken(request, out string? token));
            Assert.IsNull(token);
        }

        [TestMethod]
        [DataRow("/api/auth")]
        [DataRow("/api/auth/sessionx")]
        [DataRow("/other")]
        public void TryReadToken_OutsideThePath_ThrowsNamingThePath(string path)
        {
            HttpRequest request = CreateRequest("POST", path, AllowedOrigin, "__Secure-refresh_token=refresh-1");

            InvalidOperationException exception = Assert.ThrowsException<InvalidOperationException>(() => CreateCookie().TryReadToken(request, out string? _));

            StringAssert.Contains(exception.Message, $"\"{SessionPath}\"");
        }

        [TestMethod]
        public void TryReadToken_CookieTwice_AcceptsTheRequestWithoutAToken()
        {
            HttpRequest request = CreateRequest("POST", SessionPath, AllowedOrigin, "__Secure-refresh_token=refresh-1; __Secure-refresh_token=refresh-2");

            Assert.IsTrue(CreateCookie().TryReadToken(request, out string? token));
            Assert.IsNull(token);
        }

        [TestMethod]
        [DataRow(null)]
        [DataRow("__Secure-refresh_token=")]
        [DataRow("__secure-refresh_token=refresh-1")]
        public void TryReadToken_CookieMissingOrEmpty_AcceptsTheRequestWithoutAToken(string? cookieHeader)
        {
            HttpRequest request = CreateRequest("POST", SessionPath, AllowedOrigin, cookieHeader);

            Assert.IsTrue(CreateCookie().TryReadToken(request, out string? token));
            Assert.IsNull(token);
        }

        [TestMethod]
        public void TryReadToken_OptionUnset_Refuses()
        {
            HttpRequest request = CreateRequest("POST", SessionPath, AllowedOrigin, "__Secure-refresh_token=refresh-1");

            Assert.IsFalse(new RefreshTokenCookie(options: null).TryReadToken(request, out string? token));
            Assert.IsNull(token);
        }

        private static RefreshTokenCookie CreateCookie()
        {
            return new RefreshTokenCookie(new RefreshTokenCookieOptions { Path = SessionPath, AllowedOrigins = [AllowedOrigin] });
        }

        private static HttpRequest CreateRequest(string method, string path, string? origin, string? cookieHeader)
        {
            DefaultHttpContext context = new DefaultHttpContext();
            context.Request.Method = method;
            context.Request.Path = path;

            if (origin != null)
            {
                context.Request.Headers.Origin = origin;
            }

            if (cookieHeader != null)
            {
                context.Request.Headers.Cookie = cookieHeader;
            }

            return context.Request;
        }

        private static SessionStartResult CreateSession(string refreshToken, DateTimeOffset refreshTokenExpiresAt)
        {
            return new SessionStartResult
            {
                AuthResponse = new AuthResponse("access-1", "2026-03-01T13:00:00Z", refreshToken),
                FamilyId = "family-1",
                RefreshTokenExpiresAt = refreshTokenExpiresAt.UtcDateTime,
            };
        }

        private static ServiceProvider BuildServices(bool storeRegistered, FakeRefreshTokenStore? store = null, IReadOnlyList<string>? cookieTokenPaths = null)
        {
            ServiceCollection services = new ServiceCollection();
            services.AddSingleton<TimeProvider>(new FakeTimeProvider(Now));
            services.AddEasyReasyAuth(Secret, options =>
            {
                options.CookieTokenPaths = cookieTokenPaths ?? [];
                options.RefreshTokenCookie = new RefreshTokenCookieOptions { Path = SessionPath, AllowedOrigins = [AllowedOrigin] };
            });

            if (storeRegistered)
            {
                services.AddSingleton<IRefreshTokenStore>(store ?? new FakeRefreshTokenStore());
            }

            return services.BuildServiceProvider();
        }

        private static ServiceProvider BuildServicesWithoutTheOption()
        {
            ServiceCollection services = new ServiceCollection();
            services.AddEasyReasyAuth(Secret);
            return services.BuildServiceProvider();
        }

        /// <summary>
        /// A <c>POST</c> from the allowed origin carrying a cookie, at <paramref name="path"/>.
        /// </summary>
        private static DefaultHttpContext CreateTrustedRequestContext(IServiceProvider services, string path)
        {
            DefaultHttpContext context = CreatePostFromAllowedOrigin(services, pathBase: "");
            context.Request.Path = path;
            context.Request.Headers.Cookie = "__Secure-refresh_token=refresh-1";
            return context;
        }

        /// <summary>
        /// A <c>POST</c> from the allowed origin, which the cookie may be written on.
        /// </summary>
        private static DefaultHttpContext CreatePostFromAllowedOrigin(IServiceProvider services, string pathBase)
        {
            DefaultHttpContext context = new DefaultHttpContext { RequestServices = services };
            context.Request.PathBase = pathBase;
            context.Request.Method = "POST";
            context.Request.Headers.Origin = AllowedOrigin;
            return context;
        }

        /// <summary>
        /// A request with <paramref name="method"/> and, when given, <paramref name="origin"/>.
        /// </summary>
        private static DefaultHttpContext CreateContext(IServiceProvider services, string method, string? origin)
        {
            DefaultHttpContext context = new DefaultHttpContext { RequestServices = services };
            context.Request.Method = method;

            if (origin != null)
            {
                context.Request.Headers.Origin = origin;
            }

            return context;
        }

        private static string[] SetCookieHeaders(HttpContext context)
        {
            return context.Response.Headers[HeaderNames.SetCookie].Select(value => value ?? "").ToArray();
        }
    }
}
