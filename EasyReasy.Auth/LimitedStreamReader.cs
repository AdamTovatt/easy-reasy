namespace EasyReasy.Auth
{
    /// <summary>
    /// Reads a stream to its end up to a byte limit, for a body this server did not write: a request's, or a response
    /// from another server.
    /// </summary>
    internal static class LimitedStreamReader
    {
        /// <summary>
        /// Reads a stream to its end, up to a byte limit.
        /// </summary>
        /// <param name="body">The stream.</param>
        /// <param name="maxBytes">The most bytes to read.</param>
        /// <param name="cancellationToken">A token to cancel the operation.</param>
        /// <returns>The bytes, possibly none, or null when the stream holds more than the limit.</returns>
        public static async Task<ReadOnlyMemory<byte>?> ReadToEndAsync(Stream body, int maxBytes, CancellationToken cancellationToken)
        {
            // Grown as the body arrives, so a large limit costs only what a body uses.
            using MemoryStream copy = new MemoryStream();
            // In long, so a limit of int.MaxValue cannot wrap.
            byte[] buffer = new byte[(int)Math.Min(maxBytes + 1L, 16 * 1024)];
            int read;
            while ((read = await body.ReadAsync(buffer, cancellationToken)) > 0)
            {
                if (copy.Length + read > maxBytes)
                {
                    return null;
                }

                copy.Write(buffer, 0, read);
            }

            return new ReadOnlyMemory<byte>(copy.GetBuffer(), 0, (int)copy.Length);
        }
    }
}
