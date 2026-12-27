using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.Loader;

namespace EasyReasy.Plugins
{
    /// <summary>
    /// One plugin's assemblies, kept apart from the host's and from other plugins': its own packages and native libraries come
    /// from its folder, and the shared ones from the host.
    /// </summary>
    internal sealed class PluginLoadContext : AssemblyLoadContext
    {
        private readonly string _pluginId;
        private readonly SharedAssemblyNames _shared;
        private readonly AssemblyDependencyResolver _resolver;

        public PluginLoadContext(string pluginId, string assemblyPath, SharedAssemblyNames shared)
            : base($"plugin {pluginId}")
        {
            _pluginId = pluginId;
            _shared = shared;
            _resolver = new AssemblyDependencyResolver(assemblyPath);
        }

        /// <summary>The id of the plugin that loaded <paramref name="assembly"/>; null for one of the host's.</summary>
        public static string? PluginIdOf(Assembly assembly)
        {
            return (GetLoadContext(assembly) as PluginLoadContext)?._pluginId;
        }

        /// <summary>
        /// What of the shared assemblies the assembly at <paramref name="path"/> references, and what the plugin's own
        /// assemblies do that its references lead to, read without loading any.
        /// </summary>
        public IEnumerable<AssemblyName> SharedReferencesFrom(string path)
        {
            Queue<string> unread = new Queue<string>([path]);
            HashSet<string> found = new HashSet<string>(unread);
            while (unread.TryDequeue(out string? next))
            {
                foreach (AssemblyName reference in ReferencesOf(next))
                {
                    if (_shared.Contains(reference.Name))
                    {
                        yield return reference;
                    }
                    else if (_resolver.ResolveAssemblyToPath(reference) is { } own && found.Add(own))
                    {
                        unread.Enqueue(own);
                    }
                }
            }
        }

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            // Null has the host's context load it.
            string? path = _shared.Contains(assemblyName.Name) ? null : _resolver.ResolveAssemblyToPath(assemblyName);
            return path == null ? null : LoadFromAssemblyPath(path);
        }

        protected override nint LoadUnmanagedDll(string unmanagedDllName)
        {
            string? path = _resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
            return path == null ? 0 : LoadUnmanagedDllFromPath(path);
        }

        private static List<AssemblyName> ReferencesOf(string path)
        {
            using PEReader file = new PEReader(File.OpenRead(path));
            MetadataReader metadata = file.GetMetadataReader();
            return metadata.AssemblyReferences.Select(handle => metadata.GetAssemblyReference(handle).GetAssemblyName()).ToList();
        }
    }
}
