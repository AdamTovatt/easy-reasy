namespace EasyReasy
{
    /// <summary>
    /// Names the root namespace an assembly's embedded resources are named under. EasyReasy's build targets add it with the
    /// project's <c>RootNamespace</c> to every project that compiles against EasyReasy.
    /// </summary>
    /// <remarks>
    /// The build names each embedded resource after the project's <c>RootNamespace</c>, so <c>Images/logo.png</c> in a project
    /// with root namespace <c>Contoso</c> is embedded as <c>Contoso.Images.logo.png</c>. Without this attribute,
    /// <see cref="EmbeddedResourceProvider"/> looks resources up under the assembly's name, which misses every resource when
    /// the two differ. To name another root, set the <c>GenerateEmbeddedResourceRootNamespaceAttribute</c> property to
    /// <c>false</c> and write the attribute by hand. Read through
    /// <see cref="EmbeddedResourceNames.RootNamespaceOf(System.Reflection.Assembly)"/>.
    /// </remarks>
    [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = false, Inherited = false)]
    public sealed class EmbeddedResourceRootNamespaceAttribute : Attribute
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="EmbeddedResourceRootNamespaceAttribute"/> class.
        /// </summary>
        /// <param name="rootNamespace">The root namespace the assembly's embedded resources are named under. Empty means they carry no prefix, as with an empty <c>RootNamespace</c>.</param>
        public EmbeddedResourceRootNamespaceAttribute(string rootNamespace)
        {
            ArgumentNullException.ThrowIfNull(rootNamespace);
            RootNamespace = rootNamespace;
        }

        /// <summary>
        /// Gets the root namespace the assembly's embedded resources are named under.
        /// </summary>
        public string RootNamespace { get; }
    }
}
