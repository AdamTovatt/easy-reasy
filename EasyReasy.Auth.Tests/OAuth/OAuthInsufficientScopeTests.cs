using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using System.Net;

namespace EasyReasy.Auth.Tests
{
    /// <summary>
    /// <see cref="OAuthResults.InsufficientScope"/>: the 403 an app answers a connection whose token lacks a scope, with
    /// the challenge the MCP authorization spec asks for, naming the same protected resource metadata as the 401.
    /// </summary>
    [TestClass]
    public class OAuthInsufficientScopeTests
    {
        // Written out, not built from HostedOAuthServer.Resource the way the server builds it, so a mistake in that
        // derivation shows here. The 401 tests in OAuthDiscoveryTests pin the same URL.
        private const string ExpectedChallenge =
            "Bearer error=\"insufficient_scope\", scope=\"files:read files:write\", resource_metadata=\"https://app.example/.well-known/oauth-protected-resource/mcp\"";

        [TestMethod]
        public async Task InsufficientScope_FromAMinimalApiEndpoint_Is403WithTheSpecsChallenge()
        {
            await using HostedOAuthServer server = await HostedOAuthServer.StartAsync();
            HostedOAuthServer.ConnectedClient connected = await server.ConnectPublicClientAsync();

            using HttpResponseMessage response = await server.GetAsync(HostedOAuthServer.OpenedNeedingScopesPath, connected.Tokens.AccessToken);

            Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.AreEqual(ExpectedChallenge, response.Headers.WwwAuthenticate.ToString());
        }

        [TestMethod]
        public async Task InsufficientScope_FromAnMvcAction_Is403WithTheSpecsChallenge()
        {
            await using HostedOAuthServer server = await HostedOAuthServer.StartAsync();
            HostedOAuthServer.ConnectedClient connected = await server.ConnectPublicClientAsync();

            using HttpResponseMessage response = await server.GetAsync(OpenedConnectionsController.NeedingScopesPath, connected.Tokens.AccessToken);

            Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.AreEqual(ExpectedChallenge, response.Headers.WwwAuthenticate.ToString());
        }

        [TestMethod]
        public async Task InsufficientScope_RepeatedScope_IsWrittenOnce()
        {
            DefaultHttpContext httpContext = new DefaultHttpContext
            {
                RequestServices = new ServiceCollection().AddSingleton(OAuthServerSettings.Create(HostedOAuthServer.DefaultOptions())).BuildServiceProvider(),
            };

            await OAuthResults.InsufficientScope("files:read", "files:write", "files:read").ExecuteAsync(httpContext);

            Assert.AreEqual(ExpectedChallenge, httpContext.Response.Headers.WWWAuthenticate.ToString());
        }

        [TestMethod]
        public void InsufficientScope_IsA403()
        {
            IResult result = OAuthResults.InsufficientScope("files:write");

            Assert.AreEqual(StatusCodes.Status403Forbidden, ((IStatusCodeHttpResult)result).StatusCode);
        }

        [TestMethod]
        public void InsufficientScope_NoScopes_Throws()
        {
            Assert.ThrowsException<ArgumentException>(() => OAuthResults.InsufficientScope());
        }

        [TestMethod]
        public void InsufficientScope_Null_Throws()
        {
            Assert.ThrowsException<ArgumentNullException>(() => OAuthResults.InsufficientScope((IEnumerable<string>)null!));
        }

        [TestMethod]
        [DataRow("", DisplayName = "empty")]
        [DataRow("files write", DisplayName = "a space")]
        [DataRow("files\"write", DisplayName = "a quote")]
        [DataRow("files\\write", DisplayName = "a backslash")]
        [DataRow("filés", DisplayName = "not ASCII")]
        [DataRow("files\nwrite", DisplayName = "a control character")]
        public void InsufficientScope_NotAScopeToken_Throws(string scope)
        {
            Assert.ThrowsException<ArgumentException>(() => OAuthResults.InsufficientScope("files:read", scope));
        }

        [TestMethod]
        public async Task InsufficientScope_WithoutTheOAuthServer_ThrowsWhenExecuted()
        {
            DefaultHttpContext httpContext = new DefaultHttpContext { RequestServices = new ServiceCollection().BuildServiceProvider() };
            IResult result = OAuthResults.InsufficientScope("files:write");

            InvalidOperationException exception = await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => result.ExecuteAsync(httpContext));

            StringAssert.Contains(exception.Message, nameof(OAuthServerServiceCollectionExtensions.AddEasyReasyOAuthServer));
        }
    }
}
