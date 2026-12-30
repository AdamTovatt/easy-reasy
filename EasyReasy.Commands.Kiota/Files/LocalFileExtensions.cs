using Microsoft.Kiota.Abstractions;

namespace EasyReasy.Commands.Kiota
{
    /// <summary>
    /// Sends a <see cref="LocalFile"/> through a generated client.
    /// </summary>
    public static class LocalFileExtensions
    {
        /// <summary>
        /// The file as the single part of a multipart upload, under its own name and content type.
        /// </summary>
        /// <param name="file">The file.</param>
        /// <param name="partName">The part's name, as the endpoint reads it.</param>
        /// <param name="cancellationToken">Cancels the reading.</param>
        /// <returns>The body.</returns>
        public static async Task<MultipartBody> ToMultipartAsync(this LocalFile file, string partName, CancellationToken cancellationToken)
        {
            MultipartBody body = new MultipartBody();
            body.AddOrReplacePart(partName, file.ContentType, await File.ReadAllBytesAsync(file.Info.FullName, cancellationToken), file.Info.Name);
            return body;
        }
    }
}
