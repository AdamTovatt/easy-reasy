using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Net.Http.Headers;
using System.Security.Claims;
using System.Text;

namespace EasyReasy.Auth.Tests
{
    /// <summary>
    /// A real <see cref="WebApplication"/> with the refresh-token cookie on, mapping the body routes, the cookie routes,
    /// a provider-style sign-in on <see cref="ExternalSignInEndpoint.HandleAsync"/> both with and without the cookie,
    /// and an application's own endpoints built on the <see cref="HttpContextExtensions"/> helpers, all on a fixed
    /// clock so every <c>Max-Age</c> is exact. Used across the refresh-token cookie test classes.
    /// </summary>
    internal sealed class RefreshTokenCookieTestApp : IAsyncDisposable
    {
        public const string SessionPath = "/api/auth/session";
        public const string AllowedOrigin = "https://app.example.com";
        public const string ProviderBodyPath = "/api/auth/provider";
        public const string ProviderCookiePath = "/api/auth/provider-browser";
        public const string ProviderCookieWithoutRefreshTokenPath = "/api/auth/provider-browser-no-refresh";
        public const string OwnSignInPath = "/own/sign-in";
        public const string OwnRefreshResultPath = "/own/refresh-result";
        public const string OwnRefreshPath = SessionPath + "/own-refresh";
        public const string OwnSignOutPath = SessionPath + "/own-logout";
        public const string LoginBody = "{\"username\":\"alice\",\"password\":\"secret\"}";

        /// <summary>
        /// The refresh token lifetime the app's service issues with, so a fresh cookie's <c>Max-Age</c> is exactly its
        /// seconds.
        /// </summary>
        public static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(30);

        public static readonly DateTimeOffset Now = new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);

        public const string Secret = "super_secret_key_12345_12345_12345";

        /// <summary>
        /// The attributes of a fresh refresh-token cookie the app writes, after its value: a lifetime of exactly
        /// <see cref="RefreshTokenLifetime"/>.
        /// </summary>
        public static readonly string FreshCookieAttributes =
            $"; max-age={(long)RefreshTokenLifetime.TotalSeconds}; path={SessionPath}; secure; samesite=strict; httponly";

        /// <summary>
        /// The header that expires the refresh-token cookie.
        /// </summary>
        public const string ClearedRefreshCookie = "__Secure-refresh_token=; max-age=0; path=" + SessionPath + "; secure; samesite=strict; httponly";

        private RefreshTokenCookieTestApp(WebApplication app, HttpClient client, FakeRefreshTokenStore store, FakeTimeProvider clock)
        {
            App = app;
            Client = client;
            Store = store;
            Clock = clock;
        }

        public WebApplication App { get; }

        public HttpClient Client { get; }

        public FakeRefreshTokenStore Store { get; }

        public FakeTimeProvider Clock { get; }

        /// <param name="cookieTokenPaths">The access-token cookie's prefixes; none by default.</param>
        /// <param name="auditLogger">The audit logger to register, or none.</param>
        /// <param name="progressiveDelay">The brute-force delay's options; off by default, so requests are not slowed.</param>
        /// <param name="configureCookieEndpoints">Configures the builders the cookie routes' mapping returns.</param>
        public static async Task<RefreshTokenCookieTestApp> StartAsync(
            IReadOnlyList<string>? cookieTokenPaths = null,
            RecordingAuditLogger? auditLogger = null,
            Action<ProgressiveDelayOptions>? progressiveDelay = null,
            Action<RefreshTokenCookieEndpoints>? configureCookieEndpoints = null)
        {
            WebApplicationBuilder builder = WebApplication.CreateBuilder();
            builder.WebHost.UseTestServer();
            builder.Logging.ClearProviders();

            FakeTimeProvider clock = new FakeTimeProvider(Now);
            FakeRefreshTokenStore store = new FakeRefreshTokenStore();
            builder.Services.AddSingleton<TimeProvider>(clock);
            builder.Services.AddEasyReasyAuth(Secret, options =>
            {
                options.CookieTokenPaths = cookieTokenPaths ?? [];
                options.RefreshTokenCookie = new RefreshTokenCookieOptions { Path = SessionPath, AllowedOrigins = [AllowedOrigin] };
            });
            builder.Services.AddSingleton<IAuthRequestValidationService>(new SessionStartingValidationService());
            builder.Services.AddSingleton<IRefreshTokenStore>(store);
            builder.Services.AddSingleton<IRefreshTokenService>(provider => new RefreshTokenService(
                store, RefreshTokenLifetime, accessTokenLifetime: null, provider.GetService<IAuthAuditLogger>(), claimsResolver: null, ConcurrentSessionPolicy.AllowMultiple, clock));

            if (auditLogger != null)
            {
                builder.Services.AddSingleton<IAuthAuditLogger>(auditLogger);
            }

            WebApplication app = builder.Build();
            app.UseEasyReasyAuth(progressiveDelay ?? (options => options.Enabled = false));
            app.AddAuthEndpoints(allowRefresh: true, allowLogout: true);
            RefreshTokenCookieEndpoints cookieEndpoints = app.AddRefreshTokenCookieEndpoints();
            configureCookieEndpoints?.Invoke(cookieEndpoints);

            // Typed as a Delegate, not a RequestDelegate, so the returned IResult is executed rather than dropped.
            Func<HttpContext, Task<IResult>> providerSignIn = httpContext => ExternalSignInEndpoint.HandleAsync(httpContext, StartProviderSessionAsync);
            app.MapPost(ProviderBodyPath, (Delegate)providerSignIn);
            app.MapPost(ProviderCookiePath, (Delegate)providerSignIn).WithRefreshTokenCookie();
            Func<HttpContext, Task<IResult>> signInWithoutRefreshToken = httpContext => ExternalSignInEndpoint.HandleAsync(httpContext, (_, _) =>
                Task.FromResult(ExternalAuthResult.Succeeded("provider", new AuthResponse("access-without-refresh", Now.AddMinutes(15).ToString("o")), "alice")));
            app.MapPost(ProviderCookieWithoutRefreshTokenPath, (Delegate)signInWithoutRefreshToken).WithRefreshTokenCookie();

            app.MapPost(OwnSignInPath, async (IRefreshTokenService refreshTokenService, IJwtTokenService jwtTokenService, HttpContext httpContext) =>
            {
                SessionStartResult session = await refreshTokenService.StartSessionAsync(jwtTokenService, "alice", "user", [], []);
                return Results.Ok(await httpContext.SetRefreshTokenCookieAsync(session));
            });
            app.MapPost(OwnRefreshResultPath, async (RefreshRequest request, IRefreshTokenService refreshTokenService, IJwtTokenService jwtTokenService, HttpContext httpContext) =>
            {
                RefreshResult result = await refreshTokenService.RefreshAsync(request.RefreshToken, jwtTokenService, httpContext);
                return Results.Ok(await httpContext.SetRefreshTokenCookieAsync(result));
            });
            app.MapPost(OwnRefreshPath, async (IJwtTokenService jwtTokenService, HttpContext httpContext) =>
            {
                BrowserSessionRefreshResult result = await httpContext.RefreshWithRefreshTokenCookieAsync(jwtTokenService);
                return result.ToHttpResult();
            });
            app.MapPost(OwnSignOutPath, async (HttpContext httpContext) =>
            {
                await httpContext.SignOutWithRefreshTokenCookieAsync();
                return Results.NoContent();
            });

            await app.StartAsync();
            TestServer server = (TestServer)app.Services.GetRequiredService<IServer>();
            return new RefreshTokenCookieTestApp(app, server.CreateClient(), store, clock);
        }

        /// <summary>
        /// Starts a session for <c>alice</c> through the service directly and returns its raw refresh token, for a
        /// test that needs a cookie to send.
        /// </summary>
        public async Task<string> StartSessionAsync()
        {
            IRefreshTokenService refreshTokenService = App.Services.GetRequiredService<IRefreshTokenService>();
            SessionStartResult session = await refreshTokenService.StartSessionAsync(App.Services.GetRequiredService<IJwtTokenService>(), "alice", "user", [], []);
            return session.AuthResponse.RefreshToken!;
        }

        /// <summary>
        /// Sends a <c>POST</c> with an optional JSON body, <c>Origin</c> and refresh-token cookie.
        /// </summary>
        public Task<HttpResponseMessage> PostAsync(string path, string? origin = AllowedOrigin, string? refreshTokenCookie = null, string? json = null, string method = "POST")
        {
            HttpRequestMessage request = new HttpRequestMessage(new HttpMethod(method), path);

            if (json != null)
            {
                request.Content = new StringContent(json, Encoding.UTF8, "application/json");
            }

            if (origin != null)
            {
                request.Headers.Add("Origin", origin);
            }

            if (refreshTokenCookie != null)
            {
                request.Headers.Add("Cookie", $"{RefreshTokenCookie.CookieName}={refreshTokenCookie}");
            }

            return Client.SendAsync(request);
        }

        public static string[] SetCookieHeaders(HttpResponseMessage response)
        {
            return response.Headers.TryGetValues("Set-Cookie", out IEnumerable<string>? values) ? values.ToArray() : [];
        }

        /// <summary>
        /// The value of the refresh-token cookie the response sets, or <c>null</c> when it sets none.
        /// </summary>
        public static string? RefreshTokenCookieValue(HttpResponseMessage response)
        {
            string? header = SetCookieHeaders(response).SingleOrDefault(cookie => cookie.StartsWith(RefreshTokenCookie.CookieName + "=", StringComparison.Ordinal));
            return header is null
                ? null
                : SetCookieHeaderValue.Parse(header).Value.Value;
        }

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await App.DisposeAsync();
        }

        private static async Task<ExternalAuthResult> StartProviderSessionAsync(IJwtTokenService jwtTokenService, IRefreshTokenService? refreshTokenService)
        {
            SessionStartResult session = await refreshTokenService!.StartSessionAsync(jwtTokenService, "alice", "user", [], []);
            return ExternalAuthResult.Succeeded("provider", session.AuthResponse, "alice");
        }

        /// <summary>
        /// A validation service whose login starts a real session through the registered refresh token service and
        /// hands over only its <see cref="AuthResponse"/>, as an application's does.
        /// </summary>
        private sealed class SessionStartingValidationService : IAuthRequestValidationService
        {
            public Task<ApiKeyAuthResult> ValidateApiKeyRequestAsync(ApiKeyAuthRequest request, IJwtTokenService jwtTokenService, HttpContext? httpContext = null)
            {
                return Task.FromResult(ApiKeyAuthResult.Failed(ApiKeyAuthFailureReason.UnknownKey, attemptedClientId: request.ClientId));
            }

            public async Task<LoginResult> ValidateLoginRequestAsync(LoginAuthRequest request, IJwtTokenService jwtTokenService, HttpContext? httpContext = null)
            {
                if (request.Password != "secret")
                {
                    return LoginResult.Failed(LoginFailureReason.InvalidCredentials, request.Username);
                }

                IRefreshTokenService refreshTokenService = httpContext!.RequestServices.GetRequiredService<IRefreshTokenService>();
                SessionStartResult session = await refreshTokenService.StartSessionAsync(jwtTokenService, request.Username, "user", new List<Claim>(), []);
                return LoginResult.Succeeded(session.AuthResponse, request.Username);
            }
        }
    }
}
