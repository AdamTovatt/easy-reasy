namespace EasyReasy.Commands
{
    /// <summary>
    /// A file on this machine that a command was given to read, checked to exist before the command does anything.
    /// </summary>
    public sealed class LocalFile
    {
        private LocalFile(FileInfo info)
        {
            Info = info;
            ContentType = ContentTypes.ForPath(info.Name);
        }

        /// <summary>
        /// The file.
        /// </summary>
        public FileInfo Info { get; }

        /// <summary>
        /// The content type its extension calls for (see <see cref="ContentTypes"/>).
        /// </summary>
        public string ContentType { get; }

        /// <summary>
        /// The file at <paramref name="path"/>.
        /// </summary>
        /// <param name="path">The path the command was given.</param>
        /// <returns>The file.</returns>
        /// <exception cref="CommandException">If the path is empty, or there is no file there.</exception>
        public static LocalFile Existing(LocalPath path)
        {
            if (path.Value.Length == 0)
            {
                throw new CommandException("An empty path names no file.");
            }

            FileInfo info = new FileInfo(path.Value);

            return info.Exists ? new LocalFile(info) : throw new CommandException($"No file at {info.FullName}.");
        }
    }
}
