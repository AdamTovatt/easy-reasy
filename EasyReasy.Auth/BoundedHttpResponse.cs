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

        internal BoundedHttpResponse(HttpStatusCode statusCode, ReadOnlyMemory<byte>? body)
        {
            StatusCode = statusCode;
            IsTooLong = body == null;
            _body = body ?? ReadOnlyMemory<byte>.Empty;
        }

        /// <summary>
        /// The response's status.
        /// </summary>
        public HttpStatusCode StatusCode { get; }

        /// <summary>
        /// Whether the body was longer than the limit, so it was not kept (and, when its <c>Content-Length</c> said so,
        /// not read).
        /// </summary>
        public bool IsTooLong { get; }

        /// <summary>
        /// The body's bytes.
        /// </summary>
        /// <exception cref="InvalidOperationException">The body was longer than the limit.</exception>
        public ReadOnlyMemory<byte> Body => IsTooLong ? throw new InvalidOperationException("The body was longer than the limit, so it was not kept.") : _body;

        /// <summary>
        /// The body as UTF-8 text, without a leading byte-order mark.
        /// </summary>
        /// <returns>The text.</returns>
        /// <exception cref="InvalidOperationException">The body was longer than the limit.</exception>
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
    }
}
