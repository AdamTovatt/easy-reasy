using System.Text.Json.Nodes;

namespace EasyReasy.Commands
{
    /// <summary>
    /// Answers a tool call with the file an HTTP answer carries (<see cref="CommandResult.File"/>), for a caller whose disk the
    /// command cannot save it to.
    /// </summary>
    public static class AnsweredFile
    {
        /// <summary>
        /// The largest file answered. A tool result carries it base64-encoded, a third larger, and clients refuse an answer much
        /// past 16 MB.
        /// </summary>
        public const long MaxBytes = 10 * Megabyte;

        private const long Megabyte = 1024 * 1024;

        /// <summary>
        /// <see cref="MaxBytes"/> as a command's summary or refusal states it.
        /// </summary>
        public static string MaxSize => $"{MaxBytes / Megabyte} MB";

        /// <summary>
        /// Answers the body of <paramref name="response"/>: <paramref name="identifying"/> with the file's <c>name</c>,
        /// <c>contentType</c> and <c>bytes</c> added, and the file beside it.
        /// </summary>
        /// <param name="response">The successful answer carrying the file. Send its request with <see cref="HttpCompletionOption.ResponseHeadersRead"/>, so that a file over the cap is not read to the end first.</param>
        /// <param name="fallbackName">The file's name when the server gives none.</param>
        /// <param name="identifying">The fields saying what the file is, such as its id.</param>
        /// <param name="tooLarge">What a refusal of a file over <see cref="MaxBytes"/> says: what the file is and how to get it instead.</param>
        /// <param name="cancellationToken">Cancels the download.</param>
        /// <returns>The result.</returns>
        /// <exception cref="CommandException">If the file is over <see cref="MaxBytes"/>.</exception>
        /// <exception cref="ArgumentException">If neither the server's name nor <paramref name="fallbackName"/> names a file.</exception>
        public static async Task<CommandResult> AnswerAsync(
            HttpResponseMessage response, string fallbackName, JsonObject identifying, string tooLarge, CancellationToken cancellationToken)
        {
            // A server need not declare a length, and one that does may not keep to it, so the cap holds while reading too.
            byte[]? content = response.Content.Headers.ContentLength > MaxBytes
                ? null
                : await ReadUpToMaxAsync(response.Content, cancellationToken);

            if (content == null)
            {
                throw new CommandException(tooLarge);
            }

            ReceivedFileInfo info = ReceivedFileInfo.From(response, fallbackName);
            string contentType = info.ContentType ?? ContentTypes.Fallback;

            identifying["name"] = info.Name;
            identifying["contentType"] = contentType;
            identifying["bytes"] = content.Length;

            return CommandResult.FromNode(identifying) with { File = new CommandFile(info.Name, contentType, content) };
        }

        /// <summary>
        /// The body, or null for one over the cap.
        /// </summary>
        private static async Task<byte[]?> ReadUpToMaxAsync(HttpContent body, CancellationToken cancellationToken)
        {
            await using Stream stream = await body.ReadAsStreamAsync(cancellationToken);
            using MemoryStream buffer = new MemoryStream();
            byte[] chunk = new byte[81920];
            int read;

            while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
            {
                if (buffer.Length + read > MaxBytes)
                {
                    return null;
                }

                buffer.Write(chunk, 0, read);
            }

            return buffer.ToArray();
        }
    }
}
