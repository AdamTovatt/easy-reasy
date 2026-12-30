using System.Text;
using Microsoft.Kiota.Abstractions;
using Microsoft.Kiota.Abstractions.Serialization;

namespace EasyReasy.Commands.Kiota
{
    /// <summary>
    /// Sends a request a generated client built with a <see cref="JsonBody{T}"/> as its body, as written, in place of the
    /// model's own serialization, and reads the answer as the generated call would. Build the request with the generated
    /// <c>To…RequestInformation</c>.
    /// </summary>
    public static class RequestAdapterExtensions
    {
        /// <summary>
        /// Sends <paramref name="request"/> to an endpoint that answers with a model.
        /// </summary>
        /// <typeparam name="TBody">The body's model.</typeparam>
        /// <typeparam name="T">The answer's model.</typeparam>
        /// <param name="adapter">The client's request adapter.</param>
        /// <param name="request">The request: a POST, PUT or PATCH.</param>
        /// <param name="body">The body.</param>
        /// <param name="factory">The answer model's <c>CreateFromDiscriminatorValue</c>.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The answer, or null if the API answered with nothing.</returns>
        public static Task<T?> SendJsonAsync<TBody, T>(
            this IRequestAdapter adapter, RequestInformation request, JsonBody<TBody> body, ParsableFactory<T> factory, CancellationToken cancellationToken)
            where TBody : IParsable
            where T : IParsable
        {
            SetBody(request, body);
            return adapter.SendAsync(request, factory, cancellationToken: cancellationToken);
        }

        /// <summary>
        /// Sends <paramref name="request"/> to an endpoint that answers with a list of models.
        /// </summary>
        /// <typeparam name="TBody">The body's model.</typeparam>
        /// <typeparam name="T">The model of one entry of the answer.</typeparam>
        /// <param name="adapter">The client's request adapter.</param>
        /// <param name="request">The request: a POST, PUT or PATCH.</param>
        /// <param name="body">The body.</param>
        /// <param name="factory">The entry model's <c>CreateFromDiscriminatorValue</c>.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The answer, or null if the API answered with nothing.</returns>
        public static async Task<List<T>?> SendJsonForListAsync<TBody, T>(
            this IRequestAdapter adapter, RequestInformation request, JsonBody<TBody> body, ParsableFactory<T> factory, CancellationToken cancellationToken)
            where TBody : IParsable
            where T : IParsable
        {
            SetBody(request, body);
            IEnumerable<T>? answer = await adapter.SendCollectionAsync(request, factory, cancellationToken: cancellationToken);
            return answer?.ToList();
        }

        /// <summary>
        /// Sends <paramref name="request"/> to an endpoint that answers with nothing to read.
        /// </summary>
        /// <typeparam name="TBody">The body's model.</typeparam>
        /// <param name="adapter">The client's request adapter.</param>
        /// <param name="request">The request: a POST, PUT or PATCH.</param>
        /// <param name="body">The body.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>A task that completes when the API has answered.</returns>
        public static Task SendJsonAsync<TBody>(
            this IRequestAdapter adapter, RequestInformation request, JsonBody<TBody> body, CancellationToken cancellationToken)
            where TBody : IParsable
        {
            SetBody(request, body);
            return adapter.SendNoContentAsync(request, cancellationToken: cancellationToken);
        }

        private static void SetBody<TBody>(RequestInformation request, JsonBody<TBody> body)
            where TBody : IParsable
        {
            if (request.HttpMethod is not (Method.POST or Method.PUT or Method.PATCH))
            {
                throw new InvalidOperationException($"A JSON body is sent with a POST, a PUT or a PATCH, not a {request.HttpMethod}.");
            }

            request.SetStreamContent(new MemoryStream(Encoding.UTF8.GetBytes(body.Json)), "application/json");
        }
    }
}
