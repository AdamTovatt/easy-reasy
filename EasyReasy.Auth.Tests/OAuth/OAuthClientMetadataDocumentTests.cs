using System.Net;
using Microsoft.Extensions.DependencyInjection;

namespace EasyReasy.Auth.Tests
{
    /// <summary>
    /// A client identified by the https URL of its client ID metadata document: the server fetches the document at the
    /// authorization endpoint, checks it, and never stores the client.
    /// </summary>
    [TestClass]
    public class OAuthClientMetadataDocumentTests
    {
        private const string ClientId = "https://agent.example/oauth/client.json";
        private const string RedirectUri = "https://agent.example/callback";

        [TestMethod]
        public async Task Connect_MetadataDocumentClient_Works()
        {
            await using HostedOAuthServer server = await HostedOAuthServer.StartAsync();
            server.MetadataDocuments.Serve(ClientId, Document());

            OAuthTestAuthorization authorization = await server.OAuth.AuthorizeAsync(Client(), HostedOAuthServer.Resource);
            OAuthAuthorizationRequestDetails details = await server.OAuth.GetRequestAsync(authorization, server.SignIn());
            string code = await server.OAuth.ApproveAsync(authorization, server.SignIn());
            OAuthTestTokens tokens = await server.OAuth.RedeemCodeAsync(authorization, code);
            OAuthTestTokens refreshed = await server.OAuth.RefreshAsync(Client(), tokens.RefreshToken);

            Assert.AreEqual(OAuthClientRegistrationKind.MetadataDocument, details.Client.RegistrationKind);
            Assert.AreEqual("agent.example", details.Client.MetadataDocumentHost);
            Assert.AreEqual("Agent", details.Client.ClientName);
            Assert.AreEqual(HttpStatusCode.OK, (await server.GetMeAsync(refreshed.AccessToken)).StatusCode);
            Assert.AreEqual(0, server.Store.Clients.Count);
            HttpRequestMessage fetch = server.MetadataDocuments.Requests.Single();
            Assert.AreEqual("application/json", fetch.Headers.Accept.Single().MediaType);
        }

        [TestMethod]
        [DataRow("http://localhost:3118/callback", DisplayName = "localhost")]
        [DataRow("http://127.0.0.1:53682/callback", DisplayName = "127.0.0.1")]
        public async Task Connect_NativeClientsDocumentWithDefaultOptions_WorksOnAnyLoopbackPort(string redirectUri)
        {
            // Shaped as Claude Code's: loopback redirect URIs without a port, the request naming the session's port.
            await using HostedOAuthServer server = await HostedOAuthServer.StartAsync(HostedOAuthServer.DefaultOptions());
            server.MetadataDocuments.Serve(ClientId, "{\"client_id\":\"" + ClientId + "\",\"client_name\":\"Native Agent\",\"redirect_uris\":[\"http://localhost/callback\",\"http://127.0.0.1/callback\"],\"token_endpoint_auth_method\":\"none\"}");

            OAuthTestTokens tokens = await server.OAuth.ConnectAsync(Client() with { RedirectUri = redirectUri }, server.SignIn(), resource: HostedOAuthServer.Resource);

            Assert.AreEqual(HttpStatusCode.OK, (await server.GetMeAsync(tokens.AccessToken)).StatusCode);
        }

        [TestMethod]
        public async Task GetRequest_InternationalizedHost_ShowsItInPunycode()
        {
            await using HostedOAuthServer server = await HostedOAuthServer.StartAsync();
            const string lookAlikeClientId = "https://\u0430pple.example/client.json";
            server.MetadataDocuments.Serve(lookAlikeClientId, "{\"client_id\":\"" + lookAlikeClientId + "\",\"redirect_uris\":[\"" + RedirectUri + "\"]}");

            OAuthTestAuthorization authorization = await server.OAuth.AuthorizeAsync(Client() with { ClientId = lookAlikeClientId });
            OAuthAuthorizationRequestDetails details = await server.OAuth.GetRequestAsync(authorization, server.SignIn());

            Assert.AreEqual("xn--pple-43d.example", details.Client.MetadataDocumentHost);
        }

        [TestMethod]
        public async Task Authorize_SameClientAgain_FetchesTheDocumentOnce()
        {
            await using HostedOAuthServer server = await HostedOAuthServer.StartAsync();
            server.MetadataDocuments.Serve(ClientId, Document());

            await server.OAuth.AuthorizeAsync(Client());
            server.Clock.Advance(OAuthClientMetadataDocumentFetcher.DefaultCacheLifetime - TimeSpan.FromSeconds(1));
            await server.OAuth.AuthorizeAsync(Client());

            Assert.AreEqual(1, server.MetadataDocuments.Requests.Count);
        }

        [TestMethod]
        public async Task Authorize_AfterTheDefaultCacheLifetime_FetchesTheDocumentAgain()
        {
            await using HostedOAuthServer server = await HostedOAuthServer.StartAsync();
            server.MetadataDocuments.Serve(ClientId, Document());

            await server.OAuth.AuthorizeAsync(Client());
            server.Clock.Advance(OAuthClientMetadataDocumentFetcher.DefaultCacheLifetime);
            await server.OAuth.AuthorizeAsync(Client());

            Assert.AreEqual(2, server.MetadataDocuments.Requests.Count);
        }

        [TestMethod]
        [DataRow("Cache-Control: no-store", DisplayName = "no-store")]
        [DataRow("Cache-Control: no-cache", DisplayName = "no-cache")]
        [DataRow("Cache-Control: max-age=0", DisplayName = "max-age=0")]
        [DataRow("Cache-Control: max-age=600, no-store", DisplayName = "max-age with no-store")]
        [DataRow("Expires: 0", DisplayName = "an Expires that is not a date")]
        [DataRow("Cache-Control: no-store, max-age=abc", DisplayName = "a Cache-Control that does not parse")]
        public async Task Authorize_DocumentNotToBeKept_FetchesItEveryTime(string header)
        {
            await using HostedOAuthServer server = await HostedOAuthServer.StartAsync();
            server.MetadataDocuments.Serve(ClientId, Document(), HttpStatusCode.OK, header);

            await server.OAuth.AuthorizeAsync(Client());
            await server.OAuth.AuthorizeAsync(Client());

            Assert.AreEqual(2, server.MetadataDocuments.Requests.Count);
        }

        [TestMethod]
        [DataRow(600, new[] { "Cache-Control: max-age=600" }, DisplayName = "max-age")]
        [DataRow(100, new[] { "Cache-Control: max-age=600", "Age: 500" }, DisplayName = "max-age less the Age it had")]
        [DataRow(1200, new[] { "Date: Wed, 01 Jan 2025 00:00:00 GMT", "Expires: Wed, 01 Jan 2025 00:20:00 GMT" }, DisplayName = "Expires less Date")]
        [DataRow(3600, new[] { "Cache-Control: max-age=86400" }, DisplayName = "a day, kept the hour MaxCacheLifetime allows")]
        public async Task Authorize_DocumentWithALifetime_IsKeptForIt(int keptSeconds, string[] headers)
        {
            await using HostedOAuthServer server = await HostedOAuthServer.StartAsync();
            server.MetadataDocuments.Serve(ClientId, Document(), HttpStatusCode.OK, headers);

            await AssertKeptForAsync(server, TimeSpan.FromSeconds(keptSeconds));
        }

        [TestMethod]
        public async Task Authorize_DocumentWithExpiresAndNoDate_IsKeptUntilThenOnTheServersClock()
        {
            await using HostedOAuthServer server = await HostedOAuthServer.StartAsync();
            server.Clock.Advance(TimeSpan.FromDays(1));   // apart from the machine's clock, so reading that one shows
            DateTimeOffset now = server.Clock.GetUtcNow();
            string expires = now.AddMinutes(15).ToString("R");
            server.MetadataDocuments.Serve(ClientId, Document(), HttpStatusCode.OK, "Expires: " + expires);

            // An HTTP date drops the clock's fraction of a second, so the lifetime is a little under 15 minutes.
            await AssertKeptForAsync(server, DateTimeOffset.Parse(expires) - now);
        }

        private static async Task AssertKeptForAsync(HostedOAuthServer server, TimeSpan lifetime)
        {
            await server.OAuth.AuthorizeAsync(Client());
            server.Clock.Advance(lifetime - TimeSpan.FromSeconds(1));
            await server.OAuth.AuthorizeAsync(Client());
            int fetchesWithinTheLifetime = server.MetadataDocuments.Requests.Count;
            server.Clock.Advance(TimeSpan.FromSeconds(1));
            await server.OAuth.AuthorizeAsync(Client());

            Assert.AreEqual(1, fetchesWithinTheLifetime);
            Assert.AreEqual(2, server.MetadataDocuments.Requests.Count);
        }

        [TestMethod]
        public async Task Authorize_AfterAnUnusableDocument_FetchesTheFixedOne()
        {
            await using HostedOAuthServer server = await HostedOAuthServer.StartAsync();
            server.MetadataDocuments.Serve(ClientId, "not json");
            await Assert.ThrowsExceptionAsync<OAuthTestFlowException>(() => server.OAuth.AuthorizeAsync(Client()));
            server.MetadataDocuments.Serve(ClientId, Document());

            await server.OAuth.AuthorizeAsync(Client());

            Assert.AreEqual(1, server.Store.AuthorizationRequests.Count);
            Assert.AreEqual(2, server.MetadataDocuments.Requests.Count);
        }

        [TestMethod]
        [DataRow("{\"client_id\":\"https://agent.example/other.json\",\"redirect_uris\":[\"https://agent.example/callback\"]}", DisplayName = "client_id is another URL")]
        [DataRow("{\"client_id\":\"https://agent.example/oauth/client.json/\",\"redirect_uris\":[\"https://agent.example/callback\"]}", DisplayName = "client_id differs by a slash")]
        [DataRow("{\"client_id\":\"https://agent.example/oauth/client.json\",\"redirect_uris\":[\"https://agent.example/callback\"],\"client_secret\":\"s\"}", DisplayName = "carries a secret")]
        [DataRow("{\"client_id\":\"https://agent.example/oauth/client.json\",\"redirect_uris\":[\"https://agent.example/callback\"],\"token_endpoint_auth_method\":\"private_key_jwt\"}", DisplayName = "private_key_jwt")]
        [DataRow("{\"client_id\":\"https://agent.example/oauth/client.json\",\"redirect_uris\":[\"https://agent.example/callback\"],\"token_endpoint_auth_method\":\"client_secret_basic\"}", DisplayName = "secret method")]
        [DataRow("{\"client_id\":\"https://agent.example/oauth/client.json\"}", DisplayName = "no redirect_uris")]
        [DataRow("not json", DisplayName = "not json")]
        public async Task Authorize_UnusableDocument_Is400AndDoesNotRedirect(string document)
        {
            await using HostedOAuthServer server = await HostedOAuthServer.StartAsync();
            server.MetadataDocuments.Serve(ClientId, document);

            OAuthTestFlowException refused = await Assert.ThrowsExceptionAsync<OAuthTestFlowException>(() => server.OAuth.AuthorizeAsync(Client()));

            Assert.AreEqual(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.AreEqual("invalid_client", refused.Error);
        }

        [TestMethod]
        public async Task Authorize_RedirectUriNotInTheDocument_Is400AndDoesNotRedirect()
        {
            await using HostedOAuthServer server = await HostedOAuthServer.StartAsync();
            server.MetadataDocuments.Serve(ClientId, "{\"client_id\":\"" + ClientId + "\",\"redirect_uris\":[\"https://agent.example/elsewhere\"]}");

            OAuthTestFlowException refused = await Assert.ThrowsExceptionAsync<OAuthTestFlowException>(() => server.OAuth.AuthorizeAsync(Client()));

            Assert.AreEqual(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.AreEqual("invalid_request", refused.Error);
        }

        [TestMethod]
        [DataRow(HttpStatusCode.NotFound)]
        [DataRow(HttpStatusCode.Found)]
        [DataRow(HttpStatusCode.InternalServerError)]
        public async Task Authorize_DocumentNotAnswered200_Is400(HttpStatusCode status)
        {
            await using HostedOAuthServer server = await HostedOAuthServer.StartAsync();
            server.MetadataDocuments.Serve(ClientId, Document(), status);

            OAuthTestFlowException refused = await Assert.ThrowsExceptionAsync<OAuthTestFlowException>(() => server.OAuth.AuthorizeAsync(Client()));

            Assert.AreEqual(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.AreEqual("invalid_client", refused.Error);
            StringAssert.Contains(refused.ErrorDescription, "answered " + (int)status);
        }

        [TestMethod]
        public async Task Authorize_DocumentOverTheSizeLimit_Is400()
        {
            await using HostedOAuthServer server = await HostedOAuthServer.StartAsync();
            server.MetadataDocuments.Serve(ClientId, Document().TrimEnd('}') + ",\"padding\":\"" + new string('a', OAuthClientMetadataDocumentFetcher.MaxDocumentBytes) + "\"}");

            OAuthTestFlowException refused = await Assert.ThrowsExceptionAsync<OAuthTestFlowException>(() => server.OAuth.AuthorizeAsync(Client()));

            Assert.AreEqual(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.AreEqual("invalid_client", refused.Error);
            StringAssert.Contains(refused.ErrorDescription, "at most " + OAuthClientMetadataDocumentFetcher.MaxDocumentBytes + " bytes");
        }

        [TestMethod]
        [Timeout(10000)]
        public async Task Authorize_DocumentBodyThatNeverArrives_Is400WithinTheClientsTimeout()
        {
            // The headers arrive at once: the client's timeout alone would no longer apply to the body.
            await using HostedOAuthServer server = await HostedOAuthServer.StartAsync(setup: new HostedOAuthServerSetup
            {
                MetadataDocumentTimeout = TimeSpan.FromMilliseconds(300),
                MetadataDocuments = HostedOAuthServerMetadataDocuments.Stalling,
            });

            OAuthTestFlowException refused = await Assert.ThrowsExceptionAsync<OAuthTestFlowException>(() => server.OAuth.AuthorizeAsync(Client()));

            Assert.AreEqual(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.AreEqual("invalid_client", refused.Error);
            StringAssert.Contains(refused.ErrorDescription, "could not be fetched");
        }

        [TestMethod]
        [DataRow(false, DisplayName = "a SocketsHttpHandler")]
        [DataRow(true, DisplayName = "an HttpClientHandler")]
        public void AddEasyReasyOAuthServer_AppReplacesTheMetadataDocumentHandler_StillFollowsNoRedirects(bool httpClientHandler)
        {
            ServiceCollection services = new ServiceCollection();
            services.AddEasyReasyOAuthServer<InMemoryOAuthServerStore, FakeOAuthGrantHandler>(HostedOAuthServer.TestOptions());
            services.AddHttpClient(OAuthServerServiceCollectionExtensions.MetadataDocumentHttpClientName)
                .ConfigurePrimaryHttpMessageHandler(() => httpClientHandler ? new HttpClientHandler() : new SocketsHttpHandler());
            using ServiceProvider provider = services.BuildServiceProvider();

            Assert.IsFalse(PrimaryHttpHandler.AllowsAutoRedirect(provider, OAuthServerServiceCollectionExtensions.MetadataDocumentHttpClientName));
        }

        [TestMethod]
        public async Task Authorize_DocumentsOff_IsRefusedWithoutFetching()
        {
            await using HostedOAuthServer server = await HostedOAuthServer.StartAsync(HostedOAuthServer.TestOptions() with { AllowClientIdMetadataDocuments = false });
            server.MetadataDocuments.Serve(ClientId, Document());

            OAuthTestFlowException refused = await Assert.ThrowsExceptionAsync<OAuthTestFlowException>(() => server.OAuth.AuthorizeAsync(Client()));

            Assert.AreEqual(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.AreEqual("invalid_client", refused.Error);
            Assert.AreEqual(0, server.MetadataDocuments.Requests.Count);
        }

        [TestMethod]
        public async Task Authorize_DocumentOnALoopbackHost_IsRefusedByTheAddressGuard()
        {
            await using HostedOAuthServer server = await HostedOAuthServer.StartAsync(setup: new HostedOAuthServerSetup { MetadataDocuments = HostedOAuthServerMetadataDocuments.Real });

            OAuthTestFlowException refused = await Assert.ThrowsExceptionAsync<OAuthTestFlowException>(
                () => server.OAuth.AuthorizeAsync(Client() with { ClientId = "https://localhost:1/client.json" }));

            Assert.AreEqual(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.AreEqual("invalid_client", refused.Error);
            StringAssert.Contains(refused.ErrorDescription, "does not resolve to a public address");
        }

        [TestMethod]
        public async Task Token_MetadataDocumentClientSendingASecret_Is401()
        {
            await using HostedOAuthServer server = await HostedOAuthServer.StartAsync();
            server.MetadataDocuments.Serve(ClientId, Document());
            OAuthTestTokens tokens = await server.OAuth.ConnectAsync(Client(), server.SignIn());
            OAuthTestRegisteredClient withSecret = Client() with { ClientSecret = "made-up", AuthenticationMethod = OAuthClientAuthenticationMethod.ClientSecretPost };

            OAuthTestFlowException refused = await Assert.ThrowsExceptionAsync<OAuthTestFlowException>(() => server.OAuth.RefreshAsync(withSecret, tokens.RefreshToken));

            Assert.AreEqual(HttpStatusCode.Unauthorized, refused.StatusCode);
            Assert.AreEqual("invalid_client", refused.Error);
        }

        [TestMethod]
        [DataRow("https://agent.example/client.json", true)]
        [DataRow("https://agent.example:8443/client.json?v=1", true)]
        [DataRow("http://agent.example/client.json", false)]
        [DataRow("https://agent.example/", false)]
        [DataRow("https://agent.example", false)]
        [DataRow("https://user@agent.example/client.json", false)]
        [DataRow("https://agent.example/a/../client.json", false)]
        [DataRow("https://agent.example/./client.json", false)]
        [DataRow("https://agent.example/%2e%2e/client.json", false)]
        [DataRow("https://agent.example/client.json#x", false)]
        public void IsValid_AppliesTheDraftsRules(string clientId, bool allowed)
        {
            Assert.AreEqual(allowed, OAuthClientIdUrl.IsValid(clientId));
        }

        private static OAuthTestRegisteredClient Client()
        {
            return new OAuthTestRegisteredClient
            {
                ClientId = ClientId,
                AuthenticationMethod = OAuthClientAuthenticationMethod.None,
                RedirectUri = RedirectUri,
            };
        }

        private static string Document()
        {
            return "{\"client_id\":\"" + ClientId + "\",\"client_name\":\"Agent\",\"client_uri\":\"https://agent.example\",\"redirect_uris\":[\"" + RedirectUri + "\"],\"grant_types\":[\"authorization_code\",\"refresh_token\"],\"response_types\":[\"code\"],\"token_endpoint_auth_method\":\"none\"}";
        }
    }
}
