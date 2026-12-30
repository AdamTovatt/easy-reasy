namespace EasyReasy.Commands
{
    /// <summary>
    /// The content type to declare for a file, from its extension.
    /// </summary>
    /// <remarks>
    /// Not <c>EasyReasy.Resource</c>'s mapping: the two packages are independent, and that one types the files a web server
    /// serves while this one types the documents and photos a person hands to a command.
    /// </remarks>
    public static class ContentTypes
    {
        /// <summary>
        /// What is declared for an extension that is not one of the known ones.
        /// </summary>
        public const string Fallback = "application/octet-stream";

        private static readonly IReadOnlyDictionary<string, string> ByExtension =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [".pdf"] = "application/pdf",
                [".jpg"] = "image/jpeg",
                [".jpeg"] = "image/jpeg",
                [".png"] = "image/png",
                [".webp"] = "image/webp",
                [".gif"] = "image/gif",
                [".heic"] = "image/heic",
                [".heif"] = "image/heif",
                [".tif"] = "image/tiff",
                [".tiff"] = "image/tiff",
                [".bmp"] = "image/bmp",
                [".txt"] = "text/plain",
                [".csv"] = "text/csv",
            };

        /// <summary>
        /// The content type for <paramref name="path"/>'s extension, or <see cref="Fallback"/>.
        /// </summary>
        /// <param name="path">The file's path or name.</param>
        /// <returns>The content type.</returns>
        public static string ForPath(string path)
        {
            return ByExtension.TryGetValue(Path.GetExtension(path), out string? contentType) ? contentType : Fallback;
        }
    }
}
