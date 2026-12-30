using System.Net;
using EasyReasy.Commands.Kiota.Tests.Models;
using Microsoft.Kiota.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace EasyReasy.Commands.Kiota.Tests
{
    /// <summary>
    /// What a command reports when the API does not give it what it asked for, and whether a remote caller may read it.
    /// </summary>
    [TestClass]
    public class ApiAnswerHandlerTests
    {
        private const string Page = "<!doctype html><html></html>";

        [TestMethod]
        [DataRow(HttpStatusCode.BadRequest, """{"message":"Order not found."}""", "failed (400 BadRequest): Order not found.")]
        [DataRow(HttpStatusCode.BadRequest, "\"The page must be 1 or more.\"", "failed (400 BadRequest): The page must be 1 or more.")]
        [DataRow(HttpStatusCode.BadRequest, """{"title":"Invalid.","errors":{"Amount":["Required.","Too low."],"Date":["Invalid."]}}""", "failed (400 BadRequest): Amount: Required. Too low.; Date: Invalid.")]
        [DataRow(HttpStatusCode.Conflict, """{"title":"Conflict","detail":"Already sent."}""", "failed (409 Conflict): Already sent.")]
        [DataRow(HttpStatusCode.Conflict, "Already sent.", "failed (409 Conflict): Already sent.")]
        [DataRow(HttpStatusCode.NotFound, """{"title":"Not Found","status":404}""", "failed (404 NotFound).")]
        [DataRow(HttpStatusCode.NotFound, "", "failed (404 NotFound).")]
        [DataRow(HttpStatusCode.Forbidden, "", "was refused (403 Forbidden): your role does not allow it.")]
        public async Task SendAsync_ApisOwnRefusal_SaysWhyToARemoteCallerToo(HttpStatusCode status, string body, string expected)
        {
            ApiRefusedException exception = await RefusalAsync(new ScriptedApi(status, body));

            Assert.AreEqual($"GET /orders {expected}", exception.Message);
            Assert.AreEqual(status, exception.StatusCode);
            Assert.IsTrue(exception.IsForRemoteCaller);
        }

        [TestMethod]
        [DataRow(HttpStatusCode.Unauthorized, "", "text/plain", "The server refused the saved session (401 Unauthorized). Log in again.")]
        [DataRow(HttpStatusCode.InternalServerError, """{"message":"No route to db.internal."}""", "application/json", "GET /orders failed (500 InternalServerError): No route to db.internal.")]
        [DataRow(HttpStatusCode.BadGateway, Page, "text/html", "GET /orders failed (502 BadGateway): " + Page)]
        [DataRow(HttpStatusCode.RequestEntityTooLarge, Page, "text/html", "GET /orders failed (413 RequestEntityTooLarge): " + Page)]
        [DataRow(HttpStatusCode.Forbidden, Page, "text/html", "GET /orders was refused (403 Forbidden): your role does not allow it.")]
        [DataRow(HttpStatusCode.ProxyAuthenticationRequired, "", "text/plain", "GET /orders failed (407 ProxyAuthenticationRequired).")]
        [DataRow(HttpStatusCode.Found, "", "text/plain", "GET /orders failed (302 Found).")]
        [DataRow(HttpStatusCode.OK, Page, "text/html", "GET /orders answered with a web page instead of the API. Check the address.")]
        public async Task SendAsync_AnythingElse_IsNotForARemoteCaller(HttpStatusCode status, string body, string mediaType, string expected)
        {
            ApiRefusedException exception = await RefusalAsync(new ScriptedApi(status, body, mediaType));

            Assert.AreEqual(expected, exception.Message);
            Assert.IsFalse(exception.IsForRemoteCaller);
        }

        [TestMethod]
        public async Task SendAsync_LongReason_IsCutAtAThousandCharactersAndMarked()
        {
            ApiRefusedException exception = await RefusalAsync(new ScriptedApi(HttpStatusCode.Conflict, new string('x', 1000) + "y", "text/plain"));

            StringAssert.EndsWith(exception.Message, $": {new string('x', 1000)}…");
        }

        [TestMethod]
        [DataRow(null)]
        [DataRow("text/html")]
        [DataRow("application/json, Text/HTML;q=0.5")]
        [DataRow("text/*")]
        [DataRow("application/json, */*;q=0.1")]
        public async Task SendAsync_WebPageToARequestThatAcceptsOne_IsAnAnswer(string? accept)
        {
            using HttpResponseMessage response = await GetAnswerAsync(Page, "text/html", accept);

            Assert.AreEqual(Page, await response.Content.ReadAsStringAsync());
        }

        [TestMethod]
        [DataRow("text/plain;q=0.9")]
        [DataRow("application/json, text/plain;q=0.9")]
        [DataRow("image/jpeg")]
        [DataRow("image/*")]
        public async Task SendAsync_WebPageToARequestThatAcceptsOnlyOtherTypes_IsNotTheApi(string accept)
        {
            ApiRefusedException exception = await Assert.ThrowsExceptionAsync<ApiRefusedException>(
                () => GetAnswerAsync(Page, "text/html", accept));

            Assert.AreEqual("GET /orders answered with a web page instead of the API. Check the address.", exception.Message);
            Assert.IsFalse(exception.IsForRemoteCaller);
        }

        [TestMethod]
        public async Task SendAsync_PlainTextToARequestThatAcceptsIt_IsAnAnswer()
        {
            using HttpResponseMessage response = await GetAnswerAsync("[]", "text/plain", accept: "text/plain;q=0.9");

            Assert.AreEqual("[]", await response.Content.ReadAsStringAsync());
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public async Task SendAsync_RefusalTooLargeToBeAReason_IsNotReadToItsEnd(bool declaresItsLength)
        {
            EndlessContent content = new EndlessContent(declaresItsLength ? long.MaxValue : null);

            ApiRefusedException exception = await RefusalAsync(new ScriptedApi(HttpStatusCode.Conflict, () => content));

            Assert.AreEqual("GET /orders failed (409 Conflict).", exception.Message);
            Assert.IsTrue(content.Written < 2 * 1024 * 1024);
        }

        private static async Task<HttpResponseMessage> GetAnswerAsync(string body, string mediaType, string? accept)
        {
            ScriptedApi api = new ScriptedApi(HttpStatusCode.OK, body, mediaType);
            using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, "/orders");

            if (accept != null)
            {
                request.Headers.Add("Accept", accept);
            }

            return await api.Http.SendAsync(request);
        }

        private static Task<ApiRefusedException> RefusalAsync(ScriptedApi api)
        {
            return Assert.ThrowsExceptionAsync<ApiRefusedException>(() => GetAsync(api));
        }

        private static Task<Order?> GetAsync(ScriptedApi api)
        {
            return api.Adapter.SendAsync(ScriptedApi.Request(Method.GET), Order.CreateFromDiscriminatorValue);
        }

        /// <summary>
        /// A body that goes on until its reader gives up.
        /// </summary>
        private sealed class EndlessContent : HttpContent
        {
            private readonly long? _length;

            public EndlessContent(long? length)
            {
                _length = length;
            }

            public long Written { get; private set; }

            protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
            {
                byte[] block = new byte[64 * 1024];

                while (true)
                {
                    await stream.WriteAsync(block);
                    Written += block.Length;
                }
            }

            protected override bool TryComputeLength(out long length)
            {
                length = _length ?? 0;
                return _length != null;
            }
        }
    }
}
