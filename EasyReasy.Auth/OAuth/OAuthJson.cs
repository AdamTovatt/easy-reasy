using System.Text.Json;

namespace EasyReasy.Auth
{
    /// <summary>
    /// The fixed JSON settings the authorization server writes its responses with. The wire names are the RFCs' own and
    /// spelled out on each model, so the host's naming policy or <see cref="JsonSerializerSettings.CurrentOptions"/> never
    /// changes them.
    /// </summary>
    internal static class OAuthJson
    {
        /// <summary>
        /// The settings: no naming policy, nulls left out.
        /// </summary>
        public static readonly JsonSerializerOptions Options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = null,
            DictionaryKeyPolicy = null,
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
            WriteIndented = false,
        };

        /// <summary>
        /// The most bytes of a JSON request body or fetched document the server reads.
        /// </summary>
        public const int MaxRequestBodyBytes = 16 * 1024;

        /// <summary>
        /// Reads a request or response body as JSON, up to a byte limit.
        /// </summary>
        /// <param name="body">The body stream.</param>
        /// <param name="maxBytes">The most bytes to read.</param>
        /// <param name="cancellationToken">A token to cancel the operation.</param>
        /// <returns>The parsed document, or null when the body is empty, too large or not JSON.</returns>
        public static async Task<JsonDocument?> TryReadAsync(Stream body, int maxBytes, CancellationToken cancellationToken)
        {
            return TryParseLimited(await LimitedStreamReader.ReadToEndAsync(body, maxBytes, cancellationToken));
        }

        /// <summary>
        /// Parses a body read up to a byte limit as JSON.
        /// </summary>
        /// <param name="bytes">The body, or null when it was longer than the limit.</param>
        /// <returns>The parsed document, or null when the body is empty, too large or not JSON.</returns>
        public static JsonDocument? TryParseLimited(ReadOnlyMemory<byte>? bytes)
        {
            return bytes == null || bytes.Value.Length == 0 ? null : TryParse(bytes.Value);
        }

        /// <summary>
        /// Parses JSON.
        /// </summary>
        /// <param name="bytes">The UTF-8 JSON.</param>
        /// <returns>The document, or null when it is not JSON.</returns>
        public static JsonDocument? TryParse(ReadOnlyMemory<byte> bytes)
        {
            try
            {
                return JsonDocument.Parse(bytes);
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }
}
