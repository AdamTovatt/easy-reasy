using System.Text.Encodings.Web;
using System.Text.Json;

namespace EasyReasy.Commands
{
    /// <summary>
    /// How the JSON a caller reads is written, everywhere alike.
    /// </summary>
    internal static class CommandJson
    {
        /// <summary>
        /// Relaxed, so text in any language prints as itself rather than as <c>\u</c> escapes. What is written is read by a
        /// terminal or an agent, never placed in a web page.
        /// </summary>
        public static readonly JsonSerializerOptions WriterOptions = new JsonSerializerOptions
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
    }
}
