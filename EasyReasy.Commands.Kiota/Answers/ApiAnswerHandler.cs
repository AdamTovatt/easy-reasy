using System.Net.Http.Headers;

namespace EasyReasy.Commands.Kiota
{
    /// <summary>
    /// Turns every answer that is not what was asked for into an <see cref="ApiRefusedException"/>. Put it on the
    /// <see cref="HttpClient"/> the generated client sends on: the client by itself reports a refusal as a status code and
    /// throws away the API's reason, which is what the caller can act on.
    /// </summary>
    public sealed class ApiAnswerHandler : DelegatingHandler
    {
        // Far more than any reason needs, and little enough to hold whatever something in between answers with.
        private const int MaxRefusalBytes = 1024 * 1024;

        private const string WebPage = "text/html";

        private readonly ApiGuidance _guidance;

        /// <summary>
        /// Initializes a handler; give it the one it sends on as its <see cref="DelegatingHandler.InnerHandler"/>.
        /// </summary>
        /// <param name="guidance">What an error says when the trouble is not the request itself.</param>
        public ApiAnswerHandler(ApiGuidance guidance)
        {
            _guidance = guidance;
        }

        /// <inheritdoc />
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            // Without the query: a client may carry its credential there, and a remote caller may read this.
            string call = $"{request.Method} {request.RequestUri?.AbsolutePath}";

            HttpResponseMessage response = await base.SendAsync(request, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                using (response)
                {
                    string body = await ReadRefusalAsync(response.Content, cancellationToken);
                    throw ApiRefusedException.Unsuccessful(call, response.StatusCode, body, IsWebPage(response), _guidance);
                }
            }

            if (IsWebPage(response) && !AcceptsWebPage(request))
            {
                response.Dispose();
                throw ApiRefusedException.NotTheApi(call, response.StatusCode, _guidance);
            }

            return response;
        }

        /// <summary>
        /// The body of a refusal, or nothing for one too large to be a reason, which is not read to its end.
        /// </summary>
        private static async Task<string> ReadRefusalAsync(HttpContent content, CancellationToken cancellationToken)
        {
            try
            {
                await content.LoadIntoBufferAsync(MaxRefusalBytes, cancellationToken);
            }
            catch (HttpRequestException exception) when (exception.HttpRequestError == HttpRequestError.ConfigurationLimitExceeded)
            {
                return string.Empty;
            }

            return await content.ReadAsStringAsync(cancellationToken);
        }

        /// <summary>
        /// Whether a web page can be what the request asked for.
        /// </summary>
        /// <remarks>
        /// A request without an Accept header takes anything. A download sends none, and its file may be a web page.
        /// Looking for JSON in the header would miss calls: a generated client asks for some of them with text/plain alone.
        /// Weights are not read: q=0 excludes a type, but a generated client only lists the types it does accept.
        /// </remarks>
        private static bool AcceptsWebPage(HttpRequestMessage request)
        {
            HttpHeaderValueCollection<MediaTypeWithQualityHeaderValue> accepted = request.Headers.Accept;

            return accepted.Count == 0
                || accepted.Any(type => IsMediaType(type, WebPage) || IsMediaType(type, "text/*") || IsMediaType(type, "*/*"));
        }

        private static bool IsWebPage(HttpResponseMessage response)
        {
            return IsMediaType(response.Content.Headers.ContentType, WebPage);
        }

        private static bool IsMediaType(MediaTypeHeaderValue? value, string mediaType)
        {
            return string.Equals(value?.MediaType, mediaType, StringComparison.OrdinalIgnoreCase);
        }
    }
}
