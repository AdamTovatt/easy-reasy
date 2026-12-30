using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace EasyReasy.Commands.Kiota
{
    /// <summary>
    /// Finds the reason in the body of an unsuccessful answer: a <c>message</c>, a plain string, the validation errors or the
    /// detail of problem details, or the body as it stands.
    /// </summary>
    internal static class RefusalReason
    {
        private const int MaxLength = 1000;

        /// <summary>
        /// The reason, cut at a thousand characters; null for a body that adds nothing to the status.
        /// </summary>
        public static string? Read(string body)
        {
            string trimmed = body.Trim();
            string? reason = trimmed.Length == 0 ? null : Find(trimmed);

            return reason == null || reason.Length <= MaxLength ? reason : reason[..MaxLength] + "…";
        }

        private static string? Find(string body)
        {
            try
            {
                using JsonDocument document = JsonDocument.Parse(body);
                JsonElement root = document.RootElement;

                return root.ValueKind switch
                {
                    JsonValueKind.String => root.GetString(),
                    JsonValueKind.Object => FindIn(root, body),
                    _ => body,
                };
            }
            catch (JsonException)
            {
                // Not JSON: the body itself is the best reason there is.
                return body;
            }
        }

        private static string? FindIn(JsonElement root, string body)
        {
            if (TryGetString(root, "message", out string? message))
            {
                return message;
            }

            if (root.TryGetProperty("errors", out JsonElement errors) && errors.ValueKind == JsonValueKind.Object)
            {
                return DescribeValidationErrors(errors);
            }

            if (TryGetString(root, "detail", out string? detail))
            {
                return detail;
            }

            // Problem details with only a title, which restates the status.
            return root.TryGetProperty("title", out _) ? null : body;
        }

        /// <summary>
        /// Model validation's <c>errors</c>, each field with its messages, on one line.
        /// </summary>
        private static string DescribeValidationErrors(JsonElement errors)
        {
            return string.Join("; ", errors.EnumerateObject().Select(field =>
            {
                IEnumerable<string> messages = field.Value.ValueKind == JsonValueKind.Array
                    ? field.Value.EnumerateArray().Select(entry => entry.ToString())
                    : new[] { field.Value.ToString() };

                return $"{field.Name}: {string.Join(" ", messages)}";
            }));
        }

        private static bool TryGetString(JsonElement element, string property, [NotNullWhen(true)] out string? value)
        {
            value = element.TryGetProperty(property, out JsonElement found) && found.ValueKind == JsonValueKind.String
                ? found.GetString()
                : null;

            return value != null;
        }
    }
}
