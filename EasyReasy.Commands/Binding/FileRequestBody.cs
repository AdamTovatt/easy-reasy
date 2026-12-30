namespace EasyReasy.Commands
{
    /// <summary>
    /// A body in a file a command line names.
    /// </summary>
    internal sealed class FileRequestBody : IRequestBodySource
    {
        private readonly LocalPath _path;

        public FileRequestBody(LocalPath path)
        {
            _path = path;
        }

        public RequestBody Read()
        {
            LocalFile file = LocalFile.Existing(_path);

            try
            {
                return new RequestBody(File.ReadAllText(file.Info.FullName), RequestBodyOrigin.File(_path.Value));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                throw new CommandException($"{_path.Value} could not be read: {exception.Message}", exception);
            }
        }
    }
}
