using System.Net;
using System.Text.Json;

namespace EasyReasy.Auth.Client
{
    /// <summary>
    /// Reads why the server refused a refresh token, when it said so: EasyReasy.Auth answers a refresh its claims
    /// resolver denied with a reason as a <c>401</c> <c>application/problem+json</c> body whose <c>reason</c> member is
    /// that code.
    /// </summary>
    internal static class RefreshRefusalReason
    {
        private const string ProblemJsonMediaType = "application/problem+json";
        private const string ReasonMemberName = "reason";

        /// <summary>
        /// The code in a refused refresh's answer, or <c>null</c> when it carries none: any status but <c>401</c>, any
        /// other content type, a body that is not a JSON object, or a <c>reason</c> that is not a non-blank string.
        /// </summary>
        /// <param name="response">The refusing response.</param>
        /// <param name="body">Its body, as <see cref="ResponseBodyReader"/> read it.</param>
        /// <returns>The reason, or <c>null</c>.</returns>
        internal static string? Read(HttpResponseMessage response, string body)
        {
            if (response.StatusCode != HttpStatusCode.Unauthorized
                || !string.Equals(response.Content.Headers.ContentType?.MediaType, ProblemJsonMediaType, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            try
            {
                using JsonDocument document = JsonDocument.Parse(body);
                if (document.RootElement.ValueKind == JsonValueKind.Object
                    && document.RootElement.TryGetProperty(ReasonMemberName, out JsonElement reason)
                    && reason.ValueKind == JsonValueKind.String)
                {
                    string? value = reason.GetString();
                    return string.IsNullOrWhiteSpace(value) ? null : value;
                }

                return null;
            }
            catch (JsonException)
            {
                // A body cut at the reader's cap, or one that is not JSON: no reason, and still a refusal.
                return null;
            }
        }
    }
}
