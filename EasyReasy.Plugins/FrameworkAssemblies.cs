namespace EasyReasy.Plugins
{
    /// <summary>The names of the framework's assemblies, which this package's build targets embed in the project that references it.</summary>
    internal static class FrameworkAssemblies
    {
        private const string ListName = "EasyReasy.Plugins.FrameworkAssemblies.txt";

        /// <summary>The simple names of the framework's assemblies that the project holding <paramref name="hostClass"/> was built against.</summary>
        /// <exception cref="InvalidOperationException">The list is not in its assembly.</exception>
        public static IReadOnlyList<string> OfTheProjectOf(Type hostClass)
        {
            using Stream stream = hostClass.Assembly.GetManifestResourceStream(ListName)
                ?? throw new InvalidOperationException($"The project that holds the host's class {hostClass.Name}, {hostClass.Assembly.GetName().Name}, must reference the EasyReasy.Plugins package itself, without excluding its build assets: they embed the names of the framework's assemblies in it, and {ListName} is not there.");
            using StreamReader reader = new StreamReader(stream);
            return reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }
    }
}
