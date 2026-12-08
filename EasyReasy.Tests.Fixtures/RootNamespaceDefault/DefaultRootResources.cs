using EasyReasy;

namespace DefaultRoot
{
    /// <summary>
    /// The fixture's resources, for a <see cref="ResourceManager"/> to discover and check at startup.
    /// </summary>
    [ResourceCollection(typeof(EmbeddedResourceProvider))]
    public static class DefaultRootResources
    {
        /// <summary>
        /// A text file embedded under the root namespace.
        /// </summary>
        public static readonly Resource DefaultText = new Resource("Texts/default.txt");
    }
}
