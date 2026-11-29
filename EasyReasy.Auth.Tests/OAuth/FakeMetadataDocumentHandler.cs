using System.Net;
using System.Text;

namespace EasyReasy.Auth.Tests
{
    /// <summary>
    /// Stands in for the internet when the server fetches a client ID metadata document: answers each URL with the status
    /// and body a test set, or with headers and a body that never arrives, and records the requests.
    /// </summary>
    internal sealed class FakeMetadataDocumentHandler : HttpMessageHandler
    {
        private readonly Dictionary<string, (HttpStatusCode Status, string Body)> _documents = new Dictionary<string, (HttpStatusCode, string)>(StringComparer.Ordinal);
        private readonly HashSet<string> _stalling = new HashSet<string>(StringComparer.Ordinal);

        public List<HttpRequestMessage> Requests { get; } = new List<HttpRequestMessage>();

        public void Serve(string url, string body, HttpStatusCode status = HttpStatusCode.OK)
        {
            _documents[url] = (status, body);
        }

        /// <summary>
        /// Answers the URL with a 200 at once and a body whose bytes never arrive.
        /// </summary>
        public void ServeStalling(string url)
        {
            _stalling.Add(url);
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            string url = request.RequestUri!.OriginalString;
            if (_stalling.Contains(url))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new StallingStream()) });
            }

            if (!_documents.TryGetValue(url, out (HttpStatusCode Status, string Body) document))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            }

            return Task.FromResult(new HttpResponseMessage(document.Status)
            {
                Content = new StringContent(document.Body, Encoding.UTF8, "application/json"),
            });
        }

        /// <summary>
        /// A body whose bytes never arrive.
        /// </summary>
        private sealed class StallingStream : Stream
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

            public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
                return 0;
            }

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
