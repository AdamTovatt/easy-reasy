using System.Net;
using System.Text;
using Microsoft.Kiota.Abstractions;
using Microsoft.Kiota.Abstractions.Authentication;
using Microsoft.Kiota.Http.HttpClientLibrary;
using Microsoft.Kiota.Serialization.Json;

namespace EasyReasy.Commands.Kiota.Tests
{
    /// <summary>
    /// An API answering every request alike, reached through the handler as a generated client reaches a real one.
    /// </summary>
    internal sealed class ScriptedApi : HttpMessageHandler
    {
        private readonly HttpStatusCode _status;
        private readonly Func<HttpContent> _content;

        static ScriptedApi()
        {
            // As a generated client's constructor does.
            ApiClientBuilder.RegisterDefaultSerializer<JsonSerializationWriterFactory>();
            ApiClientBuilder.RegisterDefaultDeserializer<JsonParseNodeFactory>();
        }

        public ScriptedApi(HttpStatusCode status, string body, string mediaType = "application/json")
            : this(status, () => new StringContent(body, Encoding.UTF8, mediaType))
        {
        }

        public ScriptedApi(HttpStatusCode status, Func<HttpContent> content)
        {
            _status = status;
            _content = content;
            ApiAnswerHandler handler = new ApiAnswerHandler(new ApiGuidance
            {
                Credential = "the saved session",
                WhenRefused = "Log in again.",
                WhenForbidden = "your role does not allow it.",
                WhenNotTheApi = "Check the address.",
            })
            {
                InnerHandler = this,
            };
            Http = new HttpClient(handler) { BaseAddress = new Uri("http://api.test") };
            Adapter = new HttpClientRequestAdapter(new AnonymousAuthenticationProvider(), httpClient: Http);
        }

        public HttpClient Http { get; }

        public IRequestAdapter Adapter { get; }

        public string? SentBody { get; private set; }

        public string? SentContentType { get; private set; }

        public static RequestInformation Request(Method method)
        {
            RequestInformation request = new RequestInformation { HttpMethod = method, URI = new Uri("http://api.test/orders?page=1") };
            request.Headers.TryAdd("Accept", "application/json");
            return request;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            SentBody = request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            SentContentType = request.Content?.Headers.ContentType?.MediaType;
            return new HttpResponseMessage(_status) { Content = _content() };
        }
    }
}
