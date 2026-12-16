using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using System.Net;
using System.Security.Claims;
using System.Text.Json;

namespace EasyReasy.Auth.Tests
{
    /// <summary>
    /// <see cref="IOAuthConnectionTokenCheck"/> answers true for a token the connection key signed, whatever its
    /// lifetime, issuer or audience, and false for the app's own token, a token another secret's connection key signed,
    /// a forged one and anything that is not a JWT; and routing by it sends each token to the scheme that authenticates
    /// it.
    /// </summary>
    [TestClass]
    public class OAuthConnectionTokenCheckTests
    {
        [TestMethod]
        public async Task IsConnectionToken_RoutingAConnectionAccessToken_PicksTheConnectionSchemeWhichAuthenticatesTheClient()
        {
            await using HostedOAuthServer server = await HostedOAuthServer.StartAsync();
            HostedOAuthServer.ConnectedClient connected = await server.ConnectPublicClientAsync();

            JsonElement probe = await RouteAsync(server, connected.Tokens.AccessToken);

            Assert.AreEqual(OAuthConnectionDefaults.AuthenticationScheme, probe.GetProperty("scheme").GetString());
            Assert.IsTrue(probe.GetProperty("succeeded").GetBoolean());
            Assert.AreEqual(connected.Client.ClientId, probe.GetProperty("client_id").GetString());
        }

        [TestMethod]
        public async Task IsConnectionToken_RoutingTheAppsOwnToken_PicksTheAppsSchemeWhichAuthenticatesIt()
        {
            await using HostedOAuthServer server = await HostedOAuthServer.StartAsync();

            JsonElement probe = await RouteAsync(server, server.SignIn());

            Assert.AreEqual(JwtBearerDefaults.AuthenticationScheme, probe.GetProperty("scheme").GetString());
            Assert.IsTrue(probe.GetProperty("succeeded").GetBoolean());
            Assert.AreEqual(JsonValueKind.Null, probe.GetProperty("client_id").ValueKind);
        }

        [TestMethod]
        public async Task IsConnectionToken_RoutingAnExpiredConnectionAccessToken_PicksTheConnectionSchemeWhichRefusesIt()
        {
            await using HostedOAuthServer server = await HostedOAuthServer.StartAsync();
            HostedOAuthServer.ConnectedClient connected = await server.ConnectPublicClientAsync();
            server.Clock.Advance(HostedOAuthServer.TestOptions().AccessTokenLifetime + TimeSpan.FromHours(1));

            JsonElement probe = await RouteAsync(server, connected.Tokens.AccessToken);

            Assert.AreEqual(OAuthConnectionDefaults.AuthenticationScheme, probe.GetProperty("scheme").GetString());
            Assert.IsFalse(probe.GetProperty("succeeded").GetBoolean());
        }

        [TestMethod]
        public void IsConnectionToken_ConnectionTokenForAnotherIssuerAndResource_IsTrue()
        {
            using ServiceProvider services = AuthOnly();
            string token = ConnectionToken(HostedOAuthServer.Secret, "another-issuer", "https://other.example/mcp");

            Assert.IsTrue(services.GetRequiredService<IOAuthConnectionTokenCheck>().IsConnectionToken(token));
        }

        [TestMethod]
        public void IsConnectionToken_AnotherSecretsConnectionToken_IsFalse()
        {
            using ServiceProvider services = AuthOnly();
            string token = ConnectionToken("another_secret_key_67890_67890_67890", HostedOAuthServer.JwtIssuer, HostedOAuthServer.Resource);

            Assert.IsFalse(services.GetRequiredService<IOAuthConnectionTokenCheck>().IsConnectionToken(token));
        }

        [TestMethod]
        public async Task IsConnectionToken_PayloadChangedUnderTheSignature_IsFalse()
        {
            await using HostedOAuthServer server = await HostedOAuthServer.StartAsync();
            HostedOAuthServer.ConnectedClient connected = await server.ConnectPublicClientAsync();
            string[] parts = connected.Tokens.AccessToken.Split('.');
            string forgedPayload = Base64UrlEncoder.Encode("{\"sub\":\"person-2\"}");

            Assert.IsFalse(Check(server).IsConnectionToken(parts[0] + "." + forgedPayload + "." + parts[2]));
        }

        [TestMethod]
        public async Task IsConnectionToken_UnsignedCopyOfAConnectionToken_IsFalse()
        {
            await using HostedOAuthServer server = await HostedOAuthServer.StartAsync();
            HostedOAuthServer.ConnectedClient connected = await server.ConnectPublicClientAsync();
            string payload = connected.Tokens.AccessToken.Split('.')[1];
            string unsignedHeader = Base64UrlEncoder.Encode("{\"alg\":\"none\",\"typ\":\"JWT\"}");

            Assert.IsFalse(Check(server).IsConnectionToken(unsignedHeader + "." + payload + "."));
        }

        [TestMethod]
        [DataRow(null, DisplayName = "null")]
        [DataRow("", DisplayName = "empty")]
        [DataRow("shelf-key-0123456789abcdef", DisplayName = "an app's own key")]
        [DataRow("a.b.c", DisplayName = "three parts that are not a signed token")]
        [DataRow("eyJhbGciOiJIUzI1NiJ9.e30.!!!", DisplayName = "a signature that is not base64url")]
        [DataRow("a.b.c.d.e", DisplayName = "five parts, as an encrypted token has")]
        public void IsConnectionToken_NotAJwtOfTheConnectionKey_IsFalse(string? bearerToken)
        {
            using ServiceProvider services = AuthOnly();

            Assert.IsFalse(services.GetRequiredService<IOAuthConnectionTokenCheck>().IsConnectionToken(bearerToken));
        }

        private static ServiceProvider AuthOnly()
        {
            return new ServiceCollection().AddEasyReasyAuth(HostedOAuthServer.Secret, null).BuildServiceProvider();
        }

        private static string ConnectionToken(string secret, string issuer, string resource)
        {
            JwtSigningSettings signing = new JwtSigningSettings(JwtTokenService.SigningKeyFromSecret(secret, nameof(secret)), issuer, TimeSpan.Zero);
            return signing.CreateConnectionTokenService(resource, TimeProvider.System)
                .CreateToken("person-1", "user", Array.Empty<Claim>(), [], DateTime.UtcNow.AddMinutes(5));
        }

        private static IOAuthConnectionTokenCheck Check(HostedOAuthServer server)
        {
            return server.App.Services.GetRequiredService<IOAuthConnectionTokenCheck>();
        }

        private static async Task<JsonElement> RouteAsync(HostedOAuthServer server, string accessToken)
        {
            using HttpResponseMessage response = await server.GetAsync(HostedOAuthServer.ConnectionRoutingProbePath, accessToken);
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
            return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();
        }
    }
}
