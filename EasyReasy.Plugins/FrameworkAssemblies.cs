using System.Reflection;

namespace EasyReasy.Plugins
{
    /// <summary>The names of the framework's assemblies, which this package's build targets embed in the project that references it.</summary>
    public static class FrameworkAssemblies
    {
        private const string ListName = "EasyReasy.Plugins.FrameworkAssemblies.txt";

        /// <summary>The simple names of the framework's assemblies <paramref name="host"/> was built against.</summary>
        /// <param name="host">The host's own assembly, whose project references this package directly.</param>
        /// <exception cref="InvalidOperationException">The list is not in it.</exception>
        public static IReadOnlyList<string> NamesIn(Assembly host)
        {
            using Stream stream = host.GetManifestResourceStream(ListName)
                ?? throw new InvalidOperationException($"{host.GetName().Name} does not hold {ListName}: its project must reference the EasyReasy.Plugins package itself, without excluding its build assets.");
            using StreamReader reader = new StreamReader(stream);
            return reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }
    }
}
