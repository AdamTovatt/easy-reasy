using Microsoft.Extensions.DependencyInjection;
using System.Net;

namespace EasyReasy.Auth.Tests
{
    /// <summary>
    /// What a test host needs to sign in with the refresh-token cookie: the option's values, a fixed clock, a refresh
    /// token service over a stored session on it, and the assertion that the response kept the refresh token in the
    /// cookie and out of the body. The one home of those values for this project's cookie tests, and linked into the
    /// provider test projects, so each proves its own sign-in against the same rules.
    /// </summary>
    internal static class RefreshTokenCookieProviderSupport
    {
        public const string SessionPath = "/api/auth/session";
        public const string AllowedOrigin = "https://app.example.com";

        /// <summary>
        /// The fixed time a test host's clock starts at.
        /// </summary>
        public static readonly DateTimeOffset Now = new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);

        /// <summary>
        /// The refresh token lifetime the test service issues with, so a fresh cookie's <c>Max-Age</c> on a fixed
        /// clock is exactly its seconds.
        /// </summary>
        public static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(30);

        /// <summary>
        /// The attributes of a fresh refresh-token cookie, after its value: a lifetime of exactly
        /// <see cref="RefreshTokenLifetime"/>.
        /// </summary>
        public static readonly string FreshCookieAttributes =
            $"; max-age={(long)RefreshTokenLifetime.TotalSeconds}; path={SessionPath}; secure; samesite=strict; httponly";

        public static RefreshTokenCookieOptions CreateOptions()
        {
            return new RefreshTokenCookieOptions { Path = SessionPath, AllowedOrigins = [AllowedOrigin] };
        }

        /// <summary>
        /// Makes <paramref name="client"/> send <see cref="AllowedOrigin"/> as its <c>Origin</c> on every request, as a
        /// browser does on a page of that origin, so a sign-in marked for the cookie lets it through.
        /// </summary>
        public static void SendFromTheAllowedOrigin(HttpClient client)
        {
            client.DefaultRequestHeaders.Add("Origin", AllowedOrigin);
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
                store, RefreshTokenLifetime, accessTokenLifetime: null, auditLogger: null, claimsResolver: null, ConcurrentSessionPolicy.AllowMultiple, clock));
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
        /// Asserts a sign-in marked for the cookie was refused by its gate: 403, not to be stored, and no cookie set.
        /// </summary>
        public static void AssertRefusedByTheGate(HttpResponseMessage response)
        {
            Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.AreEqual("no-store", response.Headers.CacheControl?.ToString());
            Assert.IsFalse(response.Headers.Contains("Set-Cookie"));
        }

        /// <summary>
        /// Asserts the sign-in answered 200, set the session's refresh token in the cookie with every attribute and a
        /// fresh token's lifetime, and answered with the access token and no refresh token.
        /// </summary>
        public static async Task AssertCookieSessionAsync(HttpResponseMessage response, SessionStartResult session)
        {
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
            Assert.AreEqual(
                $"__Secure-refresh_token={session.AuthResponse.RefreshToken}{FreshCookieAttributes}",
                response.Headers.GetValues("Set-Cookie").Single(cookie => cookie.StartsWith("__Secure-refresh_token=", StringComparison.Ordinal)));
            string body = await response.Content.ReadAsStringAsync();
            StringAssert.Contains(body, session.AuthResponse.Token);
            Assert.IsFalse(body.Contains("refreshToken"), body);
            Assert.IsFalse(body.Contains(session.AuthResponse.RefreshToken!), body);
        }
    }
}
