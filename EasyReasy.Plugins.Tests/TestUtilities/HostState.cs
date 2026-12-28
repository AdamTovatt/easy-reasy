using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.Extensions.DependencyInjection;

namespace EasyReasy.Plugins.Tests.TestUtilities
{
    /// <summary>A host's services and controllers as they were when this was made.</summary>
    public sealed class HostState(IMvcBuilder mvc)
    {
        private readonly ServiceDescriptor[] _services = mvc.Services.ToArray();
        private readonly ApplicationPart[] _parts = mvc.PartManager.ApplicationParts.ToArray();

        /// <summary>Asserts that they are the same, but for the catalog of plugins that loading any registers.</summary>
        public void AssertIsAsItWas()
        {
            CollectionAssert.AreEqual(_services, mvc.Services.Where(service => service.ServiceType != typeof(PluginCatalog<string, IReadOnlyList<string>>)).ToArray());
            CollectionAssert.AreEqual(_parts, mvc.PartManager.ApplicationParts.ToArray());
        }
    }
}
