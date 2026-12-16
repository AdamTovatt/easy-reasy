using System.Net;

namespace EasyReasy.Auth.Tests
{
    /// <summary>
    /// <see cref="HttpFreshness.RemainingLifetime"/> reads a response's cache headers as RFC 9111 does.
    /// </summary>
    [TestClass]
    public class HttpFreshnessTests
    {
        private static readonly DateTimeOffset ReceivedAt = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);

        [TestMethod]
        public async Task RemainingLifetime_NoCacheHeaders_IsNull()
        {
            BoundedHttpResponse response = await ResponseAsync();

            Assert.IsNull(HttpFreshness.RemainingLifetime(response, ReceivedAt));
        }

        [TestMethod]
        [DataRow("Cache-Control: no-store", 0, DisplayName = "no-store")]
        [DataRow("Cache-Control: no-cache", 0, DisplayName = "no-cache")]
        [DataRow("Cache-Control: no-cache=\"Set-Cookie\", max-age=600", 0, DisplayName = "no-cache naming a field")]
        [DataRow("Cache-Control: max-age=0", 0, DisplayName = "max-age=0")]
        [DataRow("Cache-Control: max-age=600", 600, DisplayName = "max-age")]
        [DataRow("Cache-Control: public, max-age=600, s-maxage=60", 600, DisplayName = "s-maxage is not read")]
        [DataRow("Cache-Control: private, max-age=600", 600, DisplayName = "private is not read")]
        [DataRow("Expires: Wed, 01 Jan 2025 00:10:00 GMT", 600, DisplayName = "Expires without Date, from arrival")]
        [DataRow("Expires: Wed, 01 Jan 2025 00:10:00 GMT|Date: Tue, 31 Dec 2024 23:55:00 GMT", 900, DisplayName = "Expires less Date")]
        [DataRow("Expires: Tue, 31 Dec 2024 23:00:00 GMT", 0, DisplayName = "Expires in the past")]
        [DataRow("Expires: 0", 0, DisplayName = "an Expires that is not a date")]
        [DataRow("Cache-Control: max-age=600|Expires: Tue, 31 Dec 2024 23:00:00 GMT", 600, DisplayName = "max-age over Expires")]
        [DataRow("Cache-Control: max-age=600|Age: 500", 100, DisplayName = "less the Age it had")]
        [DataRow("Cache-Control: max-age=600|Age: 900", 0, DisplayName = "an Age past the lifetime")]
        [DataRow("Cache-Control: no-store, max-age=abc", 0, DisplayName = "a Cache-Control that does not parse")]
        [DataRow("Cache-Control: max-age=-1|Expires: Wed, 01 Jan 2025 00:10:00 GMT", 0, DisplayName = "a Cache-Control that does not parse, over Expires")]
        public async Task RemainingLifetime_CacheHeaders_AreRead(string headers, int expectedSeconds)
        {
            BoundedHttpResponse response = await ResponseAsync(headers.Split('|'));

            Assert.AreEqual(TimeSpan.FromSeconds(expectedSeconds), HttpFreshness.RemainingLifetime(response, ReceivedAt));
        }

        // Through BoundedHttpExchange, so the headers are read from the copy the response keeps after the exchange.
        private static async Task<BoundedHttpResponse> ResponseAsync(params string[] headers)
        {
            const string url = "https://server.example/document";
            OAuthTestMetadataDocuments server = new OAuthTestMetadataDocuments();
            server.Serve(url, "{}", HttpStatusCode.OK, headers);
            using HttpClient client = new HttpClient(server);
            using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, url);
            return await BoundedHttpExchange.SendAsync(client, request, 1024, CancellationToken.None);
        }
    }
}
