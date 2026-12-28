using System.Reflection;
using Microsoft.Extensions.DependencyInjection;

namespace EasyReasy.Plugins.Tests.TestUtilities
{
    /// <summary>Finds the SamplePlugin fixture's own types, which a test cannot name: each plugin has a copy of them.</summary>
    public static class PluginTypes
    {
        /// <summary>The type <paramref name="name"/> of the plugin that registered its services last, as one does whose services are being registered.</summary>
        public static Type Of(IServiceCollection services, string name)
        {
            Assembly plugin = services.Last(service => service.ServiceType.Name == "PluginGreeting").ServiceType.Assembly;
            return plugin.GetType($"SamplePlugin.{name}", throwOnError: true)!;
        }
    }
}
