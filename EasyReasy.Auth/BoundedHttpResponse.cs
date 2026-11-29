using System.Net;
using System.Text;

namespace EasyReasy.Auth
{
    /// <summary>
    /// What <see cref="BoundedHttpExchange.SendAsync"/> read: the status, and the body when it fit the size limit.
    /// </summary>
    public sealed class BoundedHttpResponse
    {
        private readonly ReadOnlyMemory<byte> _body;

        internal BoundedHttpResponse(Uri? requestUri, int maxBodyBytes, HttpStatusCode statusCode, ReadOnlyMemory<byte>? body)
        {
            RequestUri = requestUri;
            MaxBodyBytes = maxBodyBytes;
            StatusCode = statusCode;
            IsTooLong = body == null;
            _body = body ?? ReadOnlyMemory<byte>.Empty;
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
    }
}
