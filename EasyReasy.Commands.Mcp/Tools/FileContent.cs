using ModelContextProtocol.Protocol;

namespace EasyReasy.Commands.Mcp
{
    /// <summary>
    /// The block carrying a file a command answered with.
    /// </summary>
    internal static class FileContent
    {
        /// <summary>
        /// The largest image sent as an image: 5 MB once base64-encoded, the most a model's API takes of one.
        /// </summary>
        public const int MaxImageBytes = 5 * 1024 * 1024 / 4 * 3;

        // The formats a model reads as images. Any other, such as an SVG, goes as a resource.
        private static readonly HashSet<string> ImageTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "image/png",
            "image/jpeg",
            "image/gif",
            "image/webp",
        };

        /// <summary>
        /// An image a model can read as an image, which a client shows it; anything else as an embedded resource, whose address
        /// ends in the file's name so that a client saving it keeps the extension.
        /// </summary>
        public static ContentBlock For(CommandFile file, string scheme)
        {
            if (ImageTypes.Contains(file.ContentType) && file.Content.Length <= MaxImageBytes)
            {
                return ImageContentBlock.FromBytes(file.Content, file.ContentType);
            }

            string address = $"{scheme}://files/{Uri.EscapeDataString(file.Name)}";
            return new EmbeddedResourceBlock { Resource = BlobResourceContents.FromBytes(file.Content, address, file.ContentType) };
        }
    }
}
