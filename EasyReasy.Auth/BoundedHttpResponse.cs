using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace EasyReasy.Auth
{
    /// <summary>
    /// What <see cref="BoundedHttpExchange.SendAsync"/> read: the status, the headers, and the body when it fit the size
    /// limit.
    /// </summary>
    public sealed class BoundedHttpResponse
    {
        private readonly ReadOnlyMemory<byte> _body;

        // A copy of the response's headers on a message of its own, which holds no connection or stream, so they stay
        // readable after the exchange disposed the response they came on.
        private readonly HttpResponseMessage _headers;

        internal BoundedHttpResponse(Uri? requestUri, int maxBodyBytes, HttpResponseMessage response, ReadOnlyMemory<byte>? body)
        {
            RequestUri = requestUri;
            MaxBodyBytes = maxBodyBytes;
            StatusCode = response.StatusCode;
            IsTooLong = body == null;
            _body = body ?? ReadOnlyMemory<byte>.Empty;
            _headers = new HttpResponseMessage(response.StatusCode) { Content = new HeadersOnlyContent() };
            foreach (KeyValuePair<string, HeaderStringValues> header in response.Headers.NonValidated)
            {
                _headers.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }

            foreach (KeyValuePair<string, HeaderStringValues> header in response.Content.Headers.NonValidated)
            {
                _headers.Content.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }
        }

        /// <summary>
        /// The address the request was sent to.
        /// </summary>
        public Uri? RequestUri { get; }

        /// <summary>
        /// The most bytes of body that were kept.
        /// </summary>
        public int MaxBodyBytes { get; }

        /// <summary>
        /// The response's status.
        /// </summary>
        public HttpStatusCode StatusCode { get; }

        /// <summary>
        /// Whether the body was longer than <see cref="MaxBodyBytes"/>, so it was not kept (and, when its
        /// <c>Content-Length</c> said so, not read).
        /// </summary>
        public bool IsTooLong { get; }

        /// <summary>
        /// The response's headers, such as <c>Cache-Control</c> and <c>Date</c>.
        /// </summary>
        public HttpResponseHeaders Headers => _headers.Headers;

        /// <summary>
        /// The headers that came with the body, such as <c>Content-Type</c> and <c>Expires</c>. They describe the body
        /// as sent, whether or not it was kept.
        /// </summary>
        public HttpContentHeaders ContentHeaders => _headers.Content.Headers;

        /// <summary>
        /// The body's bytes.
        /// </summary>
        /// <exception cref="InvalidOperationException">The body was longer than <see cref="MaxBodyBytes"/>.</exception>
        public ReadOnlyMemory<byte> Body => IsTooLong
            ? throw new InvalidOperationException($"The response from '{RequestUri}' is longer than {MaxBodyBytes} bytes, the most of it read.")
            : _body;

        /// <summary>
        /// The body as UTF-8 text, without a leading byte-order mark.
        /// </summary>
        /// <returns>The text.</returns>
        /// <exception cref="InvalidOperationException">The body was longer than <see cref="MaxBodyBytes"/>.</exception>
        public string ReadBodyAsText()
        {
            ReadOnlySpan<byte> bytes = Body.Span;
            // As HttpContent.ReadAsStringAsync does: a parser given the mark as a character would refuse the document.
            if (bytes.StartsWith(Encoding.UTF8.Preamble))
            {
                bytes = bytes[Encoding.UTF8.Preamble.Length..];
            }

            return Encoding.UTF8.GetString(bytes);
        }

        /// <summary>
        /// Throws for a status outside 200 to 299, as <see cref="HttpResponseMessage.EnsureSuccessStatusCode"/> does: a
        /// redirect among them, for a client that follows none.
        /// </summary>
        /// <exception cref="HttpRequestException">The status is not a success; its
        /// <see cref="HttpRequestException.StatusCode"/> is the status.</exception>
        public void EnsureSuccessStatusCode()
        {
            int status = (int)StatusCode;
            if (status < 200 || status > 299)
            {
                throw new HttpRequestException($"'{RequestUri}' answered {status} ({StatusCode}), not a success.", null, StatusCode);
            }
        }

        /// <summary>
        /// A content with no body of its own, to carry the copied content headers. It reports no length, so
        /// <c>ContentLength</c> is only what the response sent.
        /// </summary>
        private sealed class HeadersOnlyContent : HttpContent
        {
            protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
            {
                return Task.CompletedTask;
            }

            protected override bool TryComputeLength(out long length)
            {
                length = 0;
                return false;
            }
        }
    }
}
