namespace EasyReasy.Auth.OpenIdConnect
{
    /// <summary>
    /// Calls a provider (for its discovery document, key set or token endpoint) through
    /// <see cref="BoundedHttpExchange"/>, so a provider, or an address its document names, cannot make the server hold an
    /// unbounded body in memory or wait past the client's timeout on a body it trickles out.
    /// </summary>
    internal static class OpenIdConnectResponseBody
    {
        /// <summary>
        /// The longest body read, in bytes: 1 MiB, far beyond a real discovery document, key set or token response.
        /// </summary>
        public const int MaxLength = 1024 * 1024;

        /// <summary>
        /// Sends the request, the whole exchange within the client's timeout.
        /// </summary>
        /// <param name="client">The package's named client.</param>
        /// <param name="request">The request.</param>
        /// <param name="cancellationToken">Cancels the exchange.</param>
        /// <returns>The status and the body, unless it was longer than <see cref="MaxLength"/>.</returns>
        /// <exception cref="HttpRequestException">The provider could not be reached.</exception>
        /// <exception cref="TaskCanceledException">The exchange took longer than the client's timeout.</exception>
        public static Task<BoundedHttpResponse> SendAsync(HttpClient client, HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return BoundedHttpExchange.SendAsync(client, request, MaxLength, cancellationToken);
        }

        /// <summary>
        /// The body as text.
        /// </summary>
        /// <param name="response">The response.</param>
        /// <param name="address">Where it came from, for the message.</param>
        /// <returns>The body.</returns>
        /// <exception cref="InvalidOperationException">The body is longer than <see cref="MaxLength"/>.</exception>
        public static string ReadText(BoundedHttpResponse response, Uri? address)
        {
            if (response.IsTooLong)
            {
                throw new InvalidOperationException($"The response from '{address}' is longer than {MaxLength} bytes, the most a provider's response is read to.");
            }

            return response.ReadBodyAsText();
        }

        /// <summary>
        /// Throws for an unsuccessful status, as <see cref="HttpResponseMessage.EnsureSuccessStatusCode"/> does.
        /// </summary>
        /// <param name="response">The response.</param>
        /// <param name="address">Where it came from, for the message.</param>
        /// <exception cref="HttpRequestException">The status is not a success, such as a redirect, which the client
        /// does not follow.</exception>
        public static void EnsureSuccess(BoundedHttpResponse response, Uri? address)
        {
            int status = (int)response.StatusCode;
            if (status < 200 || status > 299)
            {
                throw new HttpRequestException($"'{address}' answered {status} ({response.StatusCode}), not a success.", null, response.StatusCode);
            }
        }
    }
}
