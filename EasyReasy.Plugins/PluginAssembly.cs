using System.Reflection;

namespace EasyReasy.Plugins
{
    /// <summary>A plugin's server assembly, loaded in a context of its own.</summary>
    /// <param name="Context">The context.</param>
    /// <param name="Assembly">The assembly.</param>
    /// <param name="Entry">Its one class implementing the host's entry interface.</param>
    internal sealed record PluginAssembly(PluginLoadContext Context, Assembly Assembly, Type Entry)
    {
        /// <summary>Loads the assembly at <paramref name="path"/>, running none of it.</summary>
        /// <param name="pluginId">The plugin it is of.</param>
        /// <param name="path">Its full path.</param>
        /// <param name="shared">The assemblies it gets from the host.</param>
        /// <param name="contract">The host's entry interface.</param>
        public static PluginAssembly Load(string pluginId, string path, SharedAssemblyNames shared, Type contract)
        {
            PluginLoadContext context = new PluginLoadContext(pluginId, path, shared);
            Assembly assembly = context.LoadFromAssemblyPath(path);
            RequireShared(context, path);

            // Every type, not only the public ones: the host looks through them all for controllers.
            List<Type> entries = assembly.GetTypes()
                .Where(type => type.IsVisible && type.IsClass && !type.IsAbstract && type.IsAssignableTo(contract))
                .ToList();

            return entries.Count == 1
                ? new PluginAssembly(context, assembly, entries[0])
                : throw new PluginRefusedException($"Its server assembly must hold one public class implementing {contract.Name}; it holds {entries.Count}.");
        }

        /// <summary>
        /// Loads every shared assembly the plugin references. The runtime would look for each only once code that uses it
        /// runs, and loads none older than is asked for: what a host lacks refuses the plugin here, before any of it has run.
        /// </summary>
        private static void RequireShared(PluginLoadContext context, string path)
        {
            foreach (AssemblyName shared in context.SharedReferencesFrom(path))
            {
                // A host with a handler of its own for assemblies that are not found, as a test runner has, may be given an older one.
                Version? held = context.LoadFromAssemblyName(shared).GetName().Version;
                if (held < shared.Version)
                {
                    throw new PluginRefusedException($"It needs {shared.Name} {shared.Version}, and this server has {held}.");
                }
            }
        }
    }
}
