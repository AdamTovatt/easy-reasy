using System.Reflection;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace EasyReasy.Plugins.Tests.TestUtilities
{
    /// <summary>Has MVC take the sample plugin's LateGreeting, where the plugin is loaded, for a controller.</summary>
    public sealed class LateGreetingControllerProvider : IApplicationFeatureProvider<ControllerFeature>
    {
        public void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature)
        {
            // First, since the plugin adds its assembly too.
            TypeInfo? controller = parts.OfType<AssemblyPart>().SelectMany(part => part.Types).FirstOrDefault(type => type.Name == "LateGreeting");
            if (controller != null)
            {
                feature.Controllers.Add(controller);
            }
        }
    }
}
