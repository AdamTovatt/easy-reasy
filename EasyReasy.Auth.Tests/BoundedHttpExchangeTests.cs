using System.Net;
using System.Text;

namespace EasyReasy.Auth.Tests
{
    /// <summary>
    /// <see cref="BoundedHttpExchange.SendAsync"/> keeps a body only up to its limit, reads none of one whose
    /// <c>Content-Length</c> is over it, drops a leading byte-order mark from the text, and ends the whole exchange, the
    /// body included, at the client's timeout.
    /// </summary>
    [TestClass]
    public class BoundedHttpExchangeTests
    {
        private const int Limit = 64;

        [TestMethod]
        public async Task SendAsync_SizedBodyAtTheLimit_KeepsItWhole()
        {
            BoundedHttpResponse response = await SendAsync(new ByteArrayContent(Bytes(Limit)));

            Assert.IsFalse(response.IsTooLong);
            Assert.AreEqual(Limit, response.Body.Length);
        }

        [TestMethod]
        public async Task SendAsync_SizedBodyOverTheLimit_IsTooLongAndNotRead()
        {
            // The content throws if anything reads it, so only its Content-Length can have refused it.
            BoundedHttpResponse response = await SendAsync(new UnreadableContent(Limit + 1));

            Assert.IsTrue(response.IsTooLong);
            Assert.ThrowsException<InvalidOperationException>(() => response.Body);
        }

        [TestMethod]
        public async Task SendAsync_BodyOverTheLimit_KeepsTheHeaders()
        {
            const string url = "https://provider.example.test/doc";
            OAuthTestMetadataDocuments server = new OAuthTestMetadataDocuments();
            server.Serve(url, new string('x', Limit + 1), HttpStatusCode.OK, "Cache-Control: max-age=600", "Expires: Wed, 01 Jan 2025 00:10:00 GMT");
            using HttpClient client = new HttpClient(server);
            using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, url);

            BoundedHttpResponse response = await BoundedHttpExchange.SendAsync(client, request, Limit, CancellationToken.None);

            Assert.IsTrue(response.IsTooLong);
            Assert.AreEqual(TimeSpan.FromSeconds(600), response.Headers.CacheControl?.MaxAge);
            Assert.AreEqual(new DateTimeOffset(2025, 1, 1, 0, 10, 0, TimeSpan.Zero), response.ContentHeaders.Expires);
        }

        [TestMethod]
        public async Task SendAsync_UnsizedBodyAtTheLimit_KeepsItWhole()
        {
            BoundedHttpResponse response = await SendAsync(new StreamContent(new UnsizedStream(Bytes(Limit))));

            Assert.IsFalse(response.IsTooLong);
            Assert.AreEqual(Limit, response.Body.Length);
        }

        [TestMethod]
        public async Task SendAsync_UnsizedBodyOverTheLimit_IsTooLong()
        {
            BoundedHttpResponse response = await SendAsync(new StreamContent(new UnsizedStream(Bytes(Limit + 1))));

            Assert.IsTrue(response.IsTooLong);
            Assert.ThrowsException<InvalidOperationException>(() => response.ReadBodyAsText());
        }

        [TestMethod]
        public async Task SendAsync_BodyWithAByteOrderMark_ReadsAsTextWithoutIt()
        {
            byte[] body = [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes("{\"a\":1}")];

            BoundedHttpResponse response = await SendAsync(new ByteArrayContent(body));

            Assert.AreEqual("{\"a\":1}", response.ReadBodyAsText());
        }

        [TestMethod]
        public async Task SendAsync_StatusOtherThanSuccess_IsReturnedWithItsBody()
        {
            BoundedHttpResponse response = await SendAsync(new ByteArrayContent(Encoding.UTF8.GetBytes("no")), HttpStatusCode.Found);

            Assert.AreEqual(HttpStatusCode.Found, response.StatusCode);
            Assert.AreEqual("no", response.ReadBodyAsText());
        }

        [TestMethod]
        [Timeout(10000)]
        public async Task SendAsync_BodyTrickledPastTheClientsTimeout_ThrowsATimeout()
        {
            // The headers arrive at once and the body never does: the client's timeout alone would no longer apply.
            using HttpClient client = new HttpClient(new FixedResponseHandler(() => new StreamContent(new StallingStream()), HttpStatusCode.OK))
            {
                Timeout = TimeSpan.FromMilliseconds(200),
            };
            using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, "https://provider.example.test/doc");

            TaskCanceledException exception = await Assert.ThrowsExceptionAsync<TaskCanceledException>(
                () => BoundedHttpExchange.SendAsync(client, request, Limit, CancellationToken.None));

            Assert.IsInstanceOfType<TimeoutException>(exception.InnerException);
        }

        [TestMethod]
        [Timeout(10000)]
        public async Task SendAsync_CallerCancelsWhileTheBodyTrickles_ThrowsTheCallersCancellation()
        {
            using HttpClient client = new HttpClient(new FixedResponseHandler(() => new StreamContent(new StallingStream()), HttpStatusCode.OK));
            using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, "https://provider.example.test/doc");
            using CancellationTokenSource cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));

            // HttpClient reports a caller's cancellation as a TaskCanceledException too; it is passed on, not made a timeout.
            TaskCanceledException exception = await Assert.ThrowsExceptionAsync<TaskCanceledException>(
                () => BoundedHttpExchange.SendAsync(client, request, Limit, cancellation.Token));

            Assert.IsNotInstanceOfType<TimeoutException>(exception.InnerException);
        }

        [TestMethod]
        public async Task SendAsync_ConnectionDropsWhileTheBodyIsRead_ThrowsAnHttpRequestException()
        {
            // As a buffered read reports it: the server could not be read, not a read error of this server's own.
            HttpRequestException exception = await Assert.ThrowsExceptionAsync<HttpRequestException>(
                () => SendAsync(new StreamContent(new DroppingStream())));

            Assert.IsInstanceOfType<HttpIOException>(exception.InnerException);
        }

        [TestMethod]
        [DataRow(HttpStatusCode.Found)]
        [DataRow(HttpStatusCode.InternalServerError)]
        public async Task EnsureSuccessStatusCode_StatusOtherThanSuccess_ThrowsWithTheStatus(HttpStatusCode status)
        {
            BoundedHttpResponse response = await SendAsync(new ByteArrayContent(Bytes(1)), status);

            HttpRequestException exception = Assert.ThrowsException<HttpRequestException>(response.EnsureSuccessStatusCode);

            Assert.AreEqual(status, exception.StatusCode);
        }

        [TestMethod]
        public async Task SendAsync_LimitOfIntMaxValue_ReadsWithoutOverflowing()
        {
            // The read buffer is sized from the limit plus one.
            BoundedHttpResponse response = await SendAsync(new StreamContent(new UnsizedStream(Bytes(3))), maxBodyBytes: int.MaxValue);

            Assert.AreEqual(3, response.Body.Length);
        }

        private static async Task<BoundedHttpResponse> SendAsync(HttpContent content, HttpStatusCode status = HttpStatusCode.OK, int maxBodyBytes = Limit)
        {
            using HttpClient client = new HttpClient(new FixedResponseHandler(() => content, status));
            using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, "https://provider.example.test/doc");
            return await BoundedHttpExchange.SendAsync(client, request, maxBodyBytes, CancellationToken.None);
        }

        private static byte[] Bytes(int length)
        {
            return Encoding.UTF8.GetBytes(new string('x', length));
        }

        private sealed class FixedResponseHandler : HttpMessageHandler
        {
            private readonly Func<HttpContent> _content;
            private readonly HttpStatusCode _status;

            public FixedResponseHandler(Func<HttpContent> content, HttpStatusCode status)
            {
                _content = content;
                _status = status;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                return Task.FromResult(new HttpResponseMessage(_status) { Content = _content(), RequestMessage = request });
            }
        }

        /// <summary>
        /// A body of a stated length that fails if read.
        /// </summary>
        private sealed class UnreadableContent : HttpContent
        {
            private readonly long _length;

            public UnreadableContent(long length)
            {
                _length = length;
            }

            protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
            {
                throw new AssertFailedException("A body over the limit by its Content-Length was read.");
            }

            protected override bool TryComputeLength(out long length)
            {
                length = _length;
                return true;
            }
        }

        /// <summary>
        /// A body that does not know its own length, as a chunked response's does not.
        /// </summary>
        private sealed class UnsizedStream : MemoryStream
        {
            public UnsizedStream(byte[] bytes)
                : base(bytes)
            {
            }

            public override bool CanSeek => false;
        }

        /// <summary>
        /// A body whose bytes never arrive.
        /// </summary>
        private sealed class StallingStream : ReadOnlyBodyStream
        {
            public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
                return 0;
            }
        }

        /// <summary>
        /// A body whose connection drops after its first bytes, as the socket handler reports it.
        /// </summary>
        private sealed class DroppingStream : ReadOnlyBodyStream
        {
            private bool _sentFirstBytes;

            public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            {
                if (_sentFirstBytes)
                {
                    throw new HttpIOException(HttpRequestError.ResponseEnded, "The response ended prematurely.");
                }

                _sentFirstBytes = true;
                buffer.Span[0] = (byte)'{';
                return ValueTask.FromResult(1);
            }
        }

        /// <summary>
        /// A body read only forwards and asynchronously, as a response stream is.
        /// </summary>
        private abstract class ReadOnlyBodyStream : Stream
        {
            public override bool CanRead => true;

            public override bool CanSeek => false;

            public override bool CanWrite => false;

            public override long Length => throw new NotSupportedException();

            public override long Position
            {
                get => throw new NotSupportedException();
                set => throw new NotSupportedException();
            }

            public abstract override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default);

            public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            {
                return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
            }

            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

            public override void Flush()
            {
            }

            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

            public override void SetLength(long value) => throw new NotSupportedException();

            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }
    }
}
