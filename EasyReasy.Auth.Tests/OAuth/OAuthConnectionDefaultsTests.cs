using System.Text.Json;

namespace EasyReasy.Auth.Tests
{
    /// <summary>
    /// <see cref="OAuthConnectionDefaults.AuthenticationScheme"/> names the scheme a connection's token is validated by,
    /// so code of the app's own can authenticate one outside an opened endpoint.
    /// </summary>
    [TestClass]
    public class OAuthConnectionDefaultsTests
    {
        [TestMethod]
        public async Task AuthenticationScheme_ConnectionToken_Authenticates()
        {
            await using HostedOAuthServer server = await HostedOAuthServer.StartAsync();
            HostedOAuthServer.ConnectedClient connected = await server.ConnectPublicClientAsync();

            JsonElement probe = await server.GetJsonAsync(HostedOAuthServer.ConnectionSchemeProbePath, connected.Tokens.AccessToken);

            Assert.IsTrue(probe.GetProperty("succeeded").GetBoolean());
            Assert.AreEqual(connected.Client.ClientId, probe.GetProperty("client_id").GetString());
        }

        [TestMethod]
        public async Task AuthenticationScheme_FirstPartyToken_DoesNotAuthenticate()
        {
            await using HostedOAuthServer server = await HostedOAuthServer.StartAsync();

            JsonElement probe = await server.GetJsonAsync(HostedOAuthServer.ConnectionSchemeProbePath, server.SignIn());

            Assert.IsFalse(probe.GetProperty("succeeded").GetBoolean());
        }
    }
}
