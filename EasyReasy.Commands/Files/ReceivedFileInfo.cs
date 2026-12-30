using System.Net.Http.Headers;

namespace EasyReasy.Commands
{
    /// <summary>
    /// What an HTTP answer says about the file it carries.
    /// </summary>
    /// <param name="Name">The file's name, a bare file name whatever the server sent.</param>
    /// <param name="ContentType">The type the server declared, if any.</param>
    internal sealed record ReceivedFileInfo(string Name, string? ContentType)
    {
        /// <summary>
        /// Reads the file's name and type from <paramref name="response"/>.
        /// </summary>
        /// <param name="response">The answer carrying the file.</param>
        /// <param name="fallbackName">The name when the server gives none that names a file.</param>
        /// <returns>What it says.</returns>
        public static ReceivedFileInfo From(HttpResponseMessage response, string fallbackName)
        {
            ContentDispositionHeaderValue? disposition = response.Content.Headers.ContentDisposition;

            return new ReceivedFileInfo(
                BareName(disposition?.FileNameStar ?? disposition?.FileName?.Trim('"'), fallbackName),
                response.Content.Headers.ContentType?.MediaType);
        }

        /// <summary>
        /// The first of <paramref name="name"/> and <paramref name="fallbackName"/> that names a file, reduced to a name that can
        /// only name one in the folder it is saved in.
        /// </summary>
        /// <exception cref="ArgumentException">If neither names a file: a fallback that does not is the application's mistake.</exception>
        public static string BareName(string? name, string fallbackName)
        {
            return Reduce(name)
                ?? Reduce(fallbackName)
                ?? throw new ArgumentException($"'{fallbackName}' names no file.", nameof(fallbackName));
        }

        /// <summary>
        /// Reduces <paramref name="name"/>, or answers null when nothing is left. It is whatever someone once called the file: it
        /// may hold a path in either system's form, or be <c>..</c>, which names a folder.
        /// </summary>
        private static string? Reduce(string? name)
        {
            string last = (name ?? string.Empty).Split('/', '\\')[^1];
            string bare = string.Concat(last.Select(character =>
                char.IsControl(character) || Path.GetInvalidFileNameChars().Contains(character) ? '_' : character));

            return string.IsNullOrWhiteSpace(bare) || bare is "." or ".." ? null : bare;
        }
    }
}
