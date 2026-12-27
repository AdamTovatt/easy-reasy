using System.Collections.Frozen;

namespace EasyReasy.Plugins
{
    /// <summary>The simple names of the assemblies every plugin gets from the host, whatever copy it brings.</summary>
    internal sealed class SharedAssemblyNames
    {
        private readonly FrozenSet<string> _names;

        public SharedAssemblyNames(IEnumerable<string> names)
        {
            _names = names.ToFrozenSet(StringComparer.OrdinalIgnoreCase);
        }

        public bool Contains(string? simpleName)
        {
            return simpleName != null && _names.Contains(simpleName);
        }
    }
}
