namespace EasyReasy.Commands
{
    /// <summary>
    /// A body in a file a command line names.
    /// </summary>
    internal sealed class FileRequestBody : IRequestBodySource
    {
        private readonly string _path;

        public FileRequestBody(string path)
        {
            _path = path;
        }

        public RequestBody Read()
        {
            LocalFile file = LocalFile.Existing(new LocalPath(_path));

            try
            {
                return new RequestBody(File.ReadAllText(file.Info.FullName), RequestBodyOrigin.File(_path));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                throw new CommandException($"{_path} could not be read: {exception.Message}", exception);
            }
        }
    }
}
