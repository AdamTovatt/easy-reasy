using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;

namespace EasyReasy.Plugins
{
    /// <summary>
    /// Puts every route of a plugin's controllers under <c>/api/plugins/{id}/</c> whatever they declare, so no plugin's
    /// controller can take an address of the host's or of another plugin, puts <c>plugins/{id}/</c> before the names they give
    /// their endpoints, since two endpoints with one name fail every request, marks each with <see cref="PluginEndpoint"/>,
    /// and keeps them out of the OpenAPI document, which describes the host's own API. It changes the finished actions, as the
    /// last of their providers, rather than the controller models: a controller's own convention attributes run after every
    /// convention of the application.
    /// </summary>
    internal sealed class PluginRouteProvider : IActionDescriptorProvider
    {
        // The providers are run through a second time in descending order, which ends with this one.
        public int Order => int.MinValue;

        public void OnProvidersExecuting(ActionDescriptorProviderContext context)
        {
        }

        public void OnProvidersExecuted(ActionDescriptorProviderContext context)
        {
            foreach (ControllerActionDescriptor action in context.Results.OfType<ControllerActionDescriptor>().ToList())
            {
                if (PluginLoadContext.PluginIdOf(action.ControllerTypeInfo.Assembly) is not { } pluginId)
                {
                    continue;
                }

                if (action.AttributeRouteInfo == null)
                {
                    // It declares no route, so a host that maps conventional ones would answer it among its own.
                    context.Results.Remove(action);
                    continue;
                }

                // Finished, a template is whole and starts without a slash, whichever way it was declared.
                string prefix = $"api/plugins/{pluginId}";
                string? declared = action.AttributeRouteInfo.Template;
                action.AttributeRouteInfo.Template = string.IsNullOrEmpty(declared) ? prefix : $"{prefix}/{declared}";

                string named = $"plugins/{pluginId}/";
                if (action.AttributeRouteInfo.Name is { } routeName)
                {
                    action.AttributeRouteInfo.Name = named + routeName;
                }

                action.EndpointMetadata =
                [
                    .. (action.EndpointMetadata ?? []).Select(each => each is IEndpointNameMetadata { EndpointName: { } endpointName } ? new EndpointNameMetadata(named + endpointName) : each),
                    new PluginEndpoint(pluginId),
                ];
                action.Properties.Remove(typeof(ApiDescriptionActionData));
            }
        }
    }
}
