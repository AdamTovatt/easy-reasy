namespace EasyReasy.Auth
{
    /// <summary>
    /// Sends a request to another server (an identity provider, a client's metadata document) and reads its response
    /// body up to a size limit, the whole exchange within the client's <see cref="HttpClient.Timeout"/>. The other server
    /// cannot make this one hold an unbounded body in memory, or wait on a body it trickles out.
    /// </summary>
    /// <remarks>
    /// <see cref="HttpClient.Timeout"/> alone stops applying once the headers arrive when only they are awaited, and
    /// awaiting the whole body instead buffers it with no limit but the client's, which an application may raise. This
    /// bounds both.
    /// </remarks>
    public static class BoundedHttpExchange
    {
        /// <summary>
        /// Sends the request and reads the response's body, up to <paramref name="maxBodyBytes"/>. A body whose
        /// <c>Content-Length</c> is over the limit is not read; one without is read up to the limit and one byte more.
        /// </summary>
        /// <param name="client">The client to send with, whose <see cref="HttpClient.Timeout"/> bounds the whole exchange.</param>
        /// <param name="request">The request.</param>
        /// <param name="maxBodyBytes">The most bytes of body kept.</param>
        /// <param name="cancellationToken">Cancels the exchange.</param>
        /// <returns>The status, and the body unless it was longer than the limit.</returns>
        /// <exception cref="HttpRequestException">The server could not be reached, or the connection dropped while its
        /// body was read.</exception>
        /// <exception cref="TaskCanceledException">The exchange took longer than the client's timeout (its inner exception
        /// a <see cref="TimeoutException"/>, as <see cref="HttpClient"/>'s own is), or
        /// <paramref name="cancellationToken"/> was cancelled.</exception>
        public static async Task<BoundedHttpResponse> SendAsync(HttpClient client, HttpRequestMessage request, int maxBodyBytes, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(client);
            ArgumentNullException.ThrowIfNull(request);
            ArgumentOutOfRangeException.ThrowIfNegative(maxBodyBytes);

            using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(client.Timeout);
            try
            {
                using HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
                if (response.Content.Headers.ContentLength > maxBodyBytes)
                {
                    return new BoundedHttpResponse(request.RequestUri, maxBodyBytes, response.StatusCode, null);
                }

                await using Stream body = await response.Content.ReadAsStreamAsync(deadline.Token);
                ReadOnlyMemory<byte>? bytes = await LimitedStreamReader.ReadToEndAsync(body, maxBodyBytes, deadline.Token);
                return new BoundedHttpResponse(request.RequestUri, maxBodyBytes, response.StatusCode, bytes);
            }
            catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
            {
                throw new TaskCanceledException(
                    $"The exchange with '{request.RequestUri}' did not finish within the client's timeout of {client.Timeout}.",
                    new TimeoutException(exception.Message, exception));
            }
            catch (IOException exception)
            {
                // A connection dropped while the body streamed in (HttpIOException), which a buffered read reports as
                // an HttpRequestException: the server could not be read, as when it could not be reached.
                throw new HttpRequestException($"The response from '{request.RequestUri}' could not be read: {exception.Message}", exception);
            }
        }
    }
}
