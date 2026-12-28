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
        private readonly SharedAssemblyNames _shared;
        private readonly AssemblyDependencyResolver _resolver;

        public PluginLoadContext(string pluginId, string assemblyPath, SharedAssemblyNames shared)
            : base($"plugin {pluginId}")
        {
            PluginId = pluginId;
            _shared = shared;
            _resolver = new AssemblyDependencyResolver(assemblyPath);
        }

        /// <summary>The id of the plugin whose assemblies these are.</summary>
        public string PluginId { get; }

        /// <summary>Whether <paramref name="assembly"/> is of any plugin, of whichever host.</summary>
        public static bool IsOfAPlugin(Assembly assembly)
        {
            return GetLoadContext(assembly) is PluginLoadContext;
        }

        /// <summary>Whether <paramref name="assembly"/> is one of this plugin's, rather than one it shares with the host.</summary>
        public bool Owns(Assembly assembly)
        {
            return GetLoadContext(assembly) == this;
        }

        /// <summary>Whether <paramref name="type"/> is one of this plugin's own or a generic over one. An array answers both as what it is of does.</summary>
        public bool IsOver(Type type)
        {
            return Owns(type.Assembly) || type.GetGenericArguments().Any(IsOver);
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
