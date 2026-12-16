using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;

namespace EasyReasy.Auth.Testing
{
    /// <summary>
    /// Stands in for the internet when the OAuth server fetches a client ID metadata document: answers each URL with the
    /// document a test served, and 404 for any other, and records the requests. Install it with
    /// <see cref="OAuthTestServiceCollectionExtensions.AddOAuthTestMetadataDocuments"/>, so a test connects a client the
    /// way an MCP client that registers by metadata document does, with no registration.
    /// </summary>
    /// <remarks>
    /// It replaces the server's real fetch, so the public-address check, which refuses the loopback and private
    /// addresses a test would serve a document from, does not run.
    /// </remarks>
    public sealed class OAuthTestMetadataDocuments : HttpMessageHandler
    {
        private readonly ConcurrentDictionary<string, ServedDocument> _documents = new ConcurrentDictionary<string, ServedDocument>(StringComparer.Ordinal);
        private readonly List<HttpRequestMessage> _requests = new List<HttpRequestMessage>();

        /// <summary>
        /// The requests the server sent, in order.
        /// </summary>
        public IReadOnlyList<HttpRequestMessage> Requests
        {
            get
            {
                lock (_requests)
                {
                    return _requests.ToArray();
                }
            }
        }

        /// <summary>
        /// Serves a public client's metadata document at its client id, and returns the client to drive with
        /// <see cref="OAuthTestClient"/>.
        /// </summary>
        /// <param name="clientId">The client id: the https URL the document is served at.</param>
        /// <param name="redirectUri">The document's one redirect URI, which the client's authorization requests name.</param>
        /// <param name="clientName">The document's <c>client_name</c>, or null to leave it out.</param>
        /// <returns>The client.</returns>
        public OAuthTestRegisteredClient ServeClient(string clientId, string redirectUri, string? clientName = null)
        {
            ArgumentNullException.ThrowIfNull(clientId);
            ArgumentNullException.ThrowIfNull(redirectUri);

            Dictionary<string, object> document = new Dictionary<string, object>
            {
                ["client_id"] = clientId,
                ["redirect_uris"] = new[] { redirectUri },
                ["token_endpoint_auth_method"] = "none",
            };
            if (clientName != null)
            {
                document["client_name"] = clientName;
            }

            Serve(clientId, JsonSerializer.Serialize(document));
            return new OAuthTestRegisteredClient
            {
                ClientId = clientId,
                AuthenticationMethod = OAuthClientAuthenticationMethod.None,
                RedirectUri = redirectUri,
            };
        }

        /// <summary>
        /// Answers a URL with a body of your own, as JSON, replacing what was served there: a document to test the
        /// server's checks with, a status other than 200, or cache headers.
        /// </summary>
        /// <param name="url">The URL, compared exactly.</param>
        /// <param name="body">The body.</param>
        /// <param name="status">The status. Default 200.</param>
        /// <param name="headers">Headers to send, each written as on the wire, such as <c>Cache-Control: max-age=600</c>.</param>
        /// <exception cref="ArgumentException">A header is not <c>Name: value</c>, or is one a response cannot carry.</exception>
        public void Serve(string url, string body, HttpStatusCode status = HttpStatusCode.OK, params string[] headers)
        {
            ArgumentNullException.ThrowIfNull(url);
            ArgumentNullException.ThrowIfNull(body);
            ArgumentNullException.ThrowIfNull(headers);

            ServedDocument document = new ServedDocument(status, body, headers);
            using HttpResponseMessage check = document.ToResponse();   // a header that does not fit throws here, not on a fetch
            _documents[url] = document;
        }

        /// <inheritdoc />
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (_requests)
            {
                _requests.Add(request);
            }

            string url = request.RequestUri?.OriginalString ?? string.Empty;
            HttpResponseMessage response = _documents.TryGetValue(url, out ServedDocument? document)
                ? document.ToResponse()
                : new HttpResponseMessage(HttpStatusCode.NotFound);
            return Task.FromResult(response);
        }

        private sealed record ServedDocument(HttpStatusCode Status, string Body, IReadOnlyList<string> Headers)
        {
            public HttpResponseMessage ToResponse()
            {
                HttpResponseMessage response = new HttpResponseMessage(Status)
                {
                    Content = new StringContent(Body, Encoding.UTF8, "application/json"),
                };
                foreach (string header in Headers)
                {
                    string[] nameAndValue = header.Split(':', 2, StringSplitOptions.TrimEntries);
                    // A header such as Expires belongs to the content; the response's own collection refuses it.
                    if (nameAndValue.Length != 2
                        || nameAndValue[0].Length == 0
                        || (!response.Headers.TryAddWithoutValidation(nameAndValue[0], nameAndValue[1])
                            && !response.Content.Headers.TryAddWithoutValidation(nameAndValue[0], nameAndValue[1])))
                    {
                        response.Dispose();
                        throw new ArgumentException($"'{header}' is not a header a response can carry, written 'Name: value'.", "headers");
                    }
                }

                return response;
            }
        }
    }
}
