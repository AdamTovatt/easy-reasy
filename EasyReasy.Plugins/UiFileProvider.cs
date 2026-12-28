using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Primitives;

namespace EasyReasy.Plugins
{
    /// <summary>
    /// The files of a <c>ui</c> folder but for those whose name, or that of a folder they are in, starts with a dot: a
    /// <see cref="PhysicalFileProvider"/> looks at the last name alone.
    /// </summary>
    internal sealed class UiFileProvider(string folder) : IFileProvider
    {
        private readonly PhysicalFileProvider _files = new PhysicalFileProvider(folder);

        public IFileInfo GetFileInfo(string subpath)
        {
            return IsHidden(subpath) ? new NotFoundFileInfo(subpath) : _files.GetFileInfo(subpath);
        }

        public IDirectoryContents GetDirectoryContents(string subpath)
        {
            return IsHidden(subpath) ? NotFoundDirectoryContents.Singleton : _files.GetDirectoryContents(subpath);
        }

        public IChangeToken Watch(string filter)
        {
            return _files.Watch(filter);
        }

        private static bool IsHidden(string subpath)
        {
            return subpath.Split('/', '\\').Any(name => name.StartsWith('.'));
        }
    }
}
