using Microsoft.Extensions.DependencyInjection;
using System.Net;

namespace EasyReasy.Auth.Tests
{
    /// <summary>
    /// What a provider package's test host needs to sign in with the refresh-token cookie: the option, a refresh
    /// token service over a stored session on the host's clock, and the assertion that the response kept the refresh
    /// token in the cookie and out of the body. Linked into the provider test projects, so each proves its own sign-in
    /// against the same rules.
    /// </summary>
    internal static class RefreshTokenCookieProviderSupport
    {
        public const string SessionPath = "/api/auth/session";
        public const string AllowedOrigin = "https://app.example.com";

        /// <summary>
        /// The lifetime <see cref="RefreshTokenService"/> issues refresh tokens with when given none, so a fresh
        /// cookie's <c>Max-Age</c> on a fixed clock is exactly its seconds.
        /// </summary>
        public static readonly TimeSpan DefaultRefreshTokenLifetime = TimeSpan.FromDays(30);

        public static RefreshTokenCookieOptions CreateOptions()
        {
            return new RefreshTokenCookieOptions { Path = SessionPath, AllowedOrigins = [AllowedOrigin] };
        }

        /// <summary>
        /// Registers a <see cref="RefreshTokenService"/> over a <see cref="FakeRefreshTokenStore"/> on
        /// <paramref name="clock"/>. The cookie reads a provider session's expiry from the store, so the session must
        /// be a stored one.
        /// </summary>
        public static void AddStoredSessions(IServiceCollection services, TimeProvider clock)
        {
            FakeRefreshTokenStore store = new FakeRefreshTokenStore();
            services.AddSingleton<IRefreshTokenStore>(store);
            services.AddSingleton<IRefreshTokenService>(new RefreshTokenService(
                store, refreshTokenLifetime: null, accessTokenLifetime: null, auditLogger: null, claimsResolver: null, ConcurrentSessionPolicy.AllowMultiple, clock));
        }

        /// <summary>
        /// Starts a stored session for <paramref name="subject"/> through the registered service, for a provider's
        /// handler to hand back.
        /// </summary>
        public static Task<SessionStartResult> StartSessionAsync(IServiceProvider services, string subject)
        {
            return services.GetRequiredService<IRefreshTokenService>()
                .StartSessionAsync(services.GetRequiredService<IJwtTokenService>(), subject, "user", [], []);
        }

        /// <summary>
        /// Asserts the sign-in answered 200, set the session's refresh token in the cookie with every attribute and a
        /// fresh token's lifetime, and answered with the access token and no refresh token.
        /// </summary>
        public static async Task AssertCookieSessionAsync(HttpResponseMessage response, SessionStartResult session)
        {
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
            Assert.AreEqual(
                $"__Secure-refresh_token={session.AuthResponse.RefreshToken}; max-age={(long)DefaultRefreshTokenLifetime.TotalSeconds}; path={SessionPath}; secure; samesite=strict; httponly",
                response.Headers.GetValues("Set-Cookie").Single(cookie => cookie.StartsWith("__Secure-refresh_token=", StringComparison.Ordinal)));
            string body = await response.Content.ReadAsStringAsync();
            StringAssert.Contains(body, session.AuthResponse.Token);
            Assert.IsFalse(body.Contains("refreshToken"), body);
            Assert.IsFalse(body.Contains(session.AuthResponse.RefreshToken!), body);
        }
    }
}
