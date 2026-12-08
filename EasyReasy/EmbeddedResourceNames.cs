using System.Reflection;

namespace EasyReasy
{
    /// <summary>
    /// The rule for how an assembly's embedded resources are named.
    /// </summary>
    public static class EmbeddedResourceNames
    {
        /// <summary>
        /// Gets the root namespace an assembly's embedded resource names start with: the value of its
        /// <see cref="EmbeddedResourceRootNamespaceAttribute"/> when it has one, otherwise the assembly's name.
        /// </summary>
        /// <param name="assembly">The assembly whose embedded resources are looked up.</param>
        /// <returns>The root namespace, or an empty string when the resource names carry no prefix.</returns>
        public static string RootNamespaceOf(Assembly assembly)
        {
            ArgumentNullException.ThrowIfNull(assembly);

            EmbeddedResourceRootNamespaceAttribute? attribute = assembly.GetCustomAttribute<EmbeddedResourceRootNamespaceAttribute>();

            if (attribute != null)
                return attribute.RootNamespace;

            // An assembly without a name has resource names without a prefix, as EmbeddedFileProvider reads a null base namespace.
            return assembly.GetName().Name ?? string.Empty;
        }
    }
}
