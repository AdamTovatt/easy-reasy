using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Net;
using System.Text;

namespace EasyReasy.Auth.Tests
{
    /// <summary>
    /// Every route this package maps answers an anonymous caller itself, even where the application requires an
    /// authenticated user by default, except the OAuth consent routes, which take the application's own person token.
    /// Walks every endpoint carrying <see cref="LibraryRouteMetadata"/>, so a route added later is checked too.
    /// </summary>
    [TestClass]
    public class LibraryRouteAnonymousAccessTests
    {
        [TestMethod]
        public async Task LibraryRoutes_FallbackPolicyRequiresAnAuthenticatedUser_OnlyTheConsentRoutesChallenge()
        {
            await using WebApplication app = await StartAppRequiringAuthenticationByDefaultAsync();
            using HttpClient client = ((TestServer)app.Services.GetRequiredService<IServer>()).CreateClient();
            List<RouteEndpoint> libraryRoutes = app.Services.GetRequiredService<EndpointDataSource>().Endpoints
                .OfType<RouteEndpoint>()
                .Where(endpoint => endpoint.Metadata.GetMetadata<LibraryRouteMetadata>() != null)
                .ToList();
            List<string> challenged = new List<string>();

            foreach (RouteEndpoint endpoint in libraryRoutes)
            {
                HttpMethodMetadata methodMetadata = endpoint.Metadata.GetMetadata<HttpMethodMetadata>()
                    ?? throw new AssertFailedException($"{endpoint.DisplayName} maps no HTTP method.");
                string pattern = endpoint.RoutePattern.RawText
                    ?? throw new AssertFailedException($"{endpoint.DisplayName} has no route pattern text.");
                string method = methodMetadata.HttpMethods.Single();
                using HttpRequestMessage request = new HttpRequestMessage(new HttpMethod(method), ConcretePath(pattern));
                if (method == HttpMethods.Post)
                {
                    // Every field a body route reads, so each answers its own refusal rather than failing to bind.
                    request.Content = new StringContent(
                        "{\"apiKey\":\"unknown\",\"username\":\"alice\",\"password\":\"wrong\",\"refreshToken\":\"unknown\"}",
                        Encoding.UTF8,
                        "application/json");
                }

                using HttpResponseMessage response = await client.SendAsync(request);

                if (response.Headers.WwwAuthenticate.Any(challenge => challenge.Scheme == "Bearer"))
                {
                    challenged.Add($"{method} {pattern}");
                }
            }

            // Body, cookie and OAuth client routes, besides the three consent routes.
            Assert.IsTrue(libraryRoutes.Count >= 15, $"Only {libraryRoutes.Count} library routes were mapped.");
            CollectionAssert.AreEquivalent(
                new[]
                {
                    "GET /oauth/authorize/requests/{request}",
                    "POST /oauth/authorize/requests/{request}/approve",
                    "POST /oauth/authorize/requests/{request}/deny",
                },
                challenged);
        }

        private static async Task<WebApplication> StartAppRequiringAuthenticationByDefaultAsync()
        {
            WebApplicationBuilder builder = WebApplication.CreateBuilder();
            builder.WebHost.UseTestServer();
            builder.Logging.ClearProviders();
            builder.Services.AddEasyReasyAuth(RefreshTokenCookieTestApp.Secret, options =>
                options.RefreshTokenCookie = new RefreshTokenCookieOptions
                {
                    Path = RefreshTokenCookieProviderSupport.SessionPath,
                    AllowedOrigins = [RefreshTokenCookieProviderSupport.AllowedOrigin],
                });
            builder.Services.AddAuthorization(options =>
                options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
            builder.Services.AddSingleton<IAuthRequestValidationService>(new StubValidationService(succeed: false));
            builder.Services.AddSingleton<IRefreshTokenStore>(new FakeRefreshTokenStore());
            builder.Services.AddSingleton<IRefreshTokenService>(provider => new RefreshTokenService(provider.GetRequiredService<IRefreshTokenStore>()));
            builder.Services.AddEasyReasyOAuthServer<InMemoryOAuthServerStore, FakeOAuthGrantHandler>(HostedOAuthServer.DefaultOptions());

            WebApplication app = builder.Build();
            app.UseEasyReasyAuth(options => options.Enabled = false);
            app.AddAuthEndpoints(allowRefresh: true, allowLogout: true);
            app.AddRefreshTokenCookieEndpoints();
            app.AddOAuthServerEndpoints();
            await app.StartAsync();
            return app;
        }

        /// <summary>
        /// The route's pattern with each parameter filled in, so a request reaches it.
        /// </summary>
        private static string ConcretePath(string pattern)
        {
            return string.Join("/", pattern.Split('/').Select(segment => segment.StartsWith('{') ? "unknown" : segment));
        }
    }
}
