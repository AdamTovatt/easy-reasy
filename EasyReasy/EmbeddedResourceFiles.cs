using Microsoft.Extensions.FileProviders;
using System.Reflection;

namespace EasyReasy
{
    /// <summary>
    /// Opens an assembly's embedded files by their path relative to its root namespace, without a <see cref="ResourceManager"/>.
    /// </summary>
    public static class EmbeddedResourceFiles
    {
        /// <summary>
        /// Opens an embedded file of an assembly by its path relative to the assembly's root namespace, the root
        /// <see cref="EmbeddedResourceNames.RootNamespaceOf(Assembly)"/> names.
        /// </summary>
        /// <param name="assembly">The assembly the file is embedded in.</param>
        /// <param name="path">The file's path relative to the root namespace, such as <c>Fonts/Body.ttf</c>.</param>
        /// <returns>A stream for reading the file, which the caller disposes.</returns>
        /// <exception cref="FileNotFoundException">Thrown when the assembly has no embedded file at the path.</exception>
        public static Stream OpenRead(Assembly assembly, string path)
        {
            ArgumentNullException.ThrowIfNull(assembly);
            ArgumentNullException.ThrowIfNull(path);

            IFileInfo fileInfo = CreateFileProvider(assembly).GetFileInfo(path);

            if (!fileInfo.Exists)
                throw new FileNotFoundException($"Assembly '{assembly.GetName().Name}' has no embedded file '{path}' under root namespace '{EmbeddedResourceNames.RootNamespaceOf(assembly)}'.", path);

            return fileInfo.CreateReadStream();
        }

        /// <summary>
        /// Creates the file provider that finds an assembly's embedded files under its root namespace.
        /// </summary>
        /// <param name="assembly">The assembly the files are embedded in.</param>
        /// <returns>The file provider.</returns>
        internal static EmbeddedFileProvider CreateFileProvider(Assembly assembly)
        {
            return new EmbeddedFileProvider(assembly, EmbeddedResourceNames.RootNamespaceOf(assembly));
        }
    }
}
