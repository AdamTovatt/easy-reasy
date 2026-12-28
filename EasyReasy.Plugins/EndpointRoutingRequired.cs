using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace EasyReasy.Plugins
{
    /// <summary>
    /// Refuses MVC without endpoint routing (<c>UseMvc</c>), which looks at no endpoint's metadata: a plugin's controllers would
    /// answer whoever asks, whatever the host says. As a validation it runs after everything that sets the options.
    /// </summary>
    internal sealed class EndpointRoutingRequired : IValidateOptions<MvcOptions>
    {
        public ValidateOptionsResult Validate(string? name, MvcOptions options)
        {
            return options.EnableEndpointRouting
                ? ValidateOptionsResult.Success
                : ValidateOptionsResult.Fail("Plugins' controllers need endpoint routing: without it nothing guards them. Leave MvcOptions.EnableEndpointRouting on, and map controllers with MapControllers.");
        }
    }
}
