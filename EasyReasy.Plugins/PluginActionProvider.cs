using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Routing;

namespace EasyReasy.Plugins
{
    /// <summary>
    /// Finishes the actions of one plugin's controllers, whatever they declare:
    /// <list type="bullet">
    /// <item>their routes go under <c>/api/plugins/{id}/</c>, so none takes an address of the host's or of another plugin;</item>
    /// <item>the names of their endpoints go after <c>plugins/{id}/</c>, since two endpoints with one name fail every request;</item>
    /// <item>they are guarded as the host says;</item>
    /// <item>they are left out of the OpenAPI document, which describes the host's own API.</item>
    /// </list>
    /// It changes the finished actions, as the last of their providers, rather than the controller models: a controller's own
    /// convention attributes run after every convention of the application.
    /// </summary>
    /// <param name="plugin">The plugin, whose actions alone it changes: another may be of a host with another rule.</param>
    /// <param name="accessTo">Who may call an action, by the attributes on its controller and on it; null leaves it as it is written.</param>
    internal sealed class PluginActionProvider(PluginLoadContext plugin, Func<IReadOnlyList<Attribute>, AuthorizationPolicy?> accessTo) : IActionDescriptorProvider
    {
        // Before the routes of its endpoints, and before their names.
        private readonly string _routePrefix = $"api/plugins/{plugin.PluginId}";
        private readonly string _namePrefix = $"plugins/{plugin.PluginId}/";

        // The answers of when the plugin was loaded, so that what was checked then is what guards it: MVC builds the actions again.
        private readonly ConcurrentDictionary<(Type Controller, MethodInfo Method), AuthorizationPolicy?> _access = new();

        // The providers are run through a second time in descending order, which ends with this one.
        public int Order => int.MinValue;

        public void OnProvidersExecuting(ActionDescriptorProviderContext context)
        {
        }

        public void OnProvidersExecuted(ActionDescriptorProviderContext context)
        {
            foreach (ControllerActionDescriptor action in context.Results.OfType<ControllerActionDescriptor>().ToList())
            {
                if (AssemblyLoadContext.GetLoadContext(action.ControllerTypeInfo.Assembly) != plugin)
                {
                    continue;
                }

                if (action.AttributeRouteInfo == null)
                {
                    // It declares no route, so a host that maps conventional ones would answer it among its own.
                    context.Results.Remove(action);
                    continue;
                }

                Confine(action.AttributeRouteInfo);
                IEnumerable<object> metadata = (action.EndpointMetadata ?? []).Select(WithNameOfItsOwn);
                action.EndpointMetadata = [.. Guarded(metadata, AccessTo(action))];
                action.Properties.Remove(typeof(ApiDescriptionActionData));
            }
        }

        private void Confine(AttributeRouteInfo route)
        {
            // Finished, a template is whole and starts without a slash, whichever way it was declared.
            route.Template = string.IsNullOrEmpty(route.Template) ? _routePrefix : $"{_routePrefix}/{route.Template}";
            if (route.Name != null)
            {
                route.Name = _namePrefix + route.Name;
            }
        }

        private object WithNameOfItsOwn(object metadata)
        {
            return metadata is IEndpointNameMetadata { EndpointName: { } name } ? new EndpointNameMetadata(_namePrefix + name) : metadata;
        }

        private AuthorizationPolicy? AccessTo(ControllerActionDescriptor action)
        {
            return _access.GetOrAdd((action.ControllerTypeInfo, action.MethodInfo), _ => accessTo(AttributesOf(action)));
        }

        private static IEnumerable<object> Guarded(IEnumerable<object> metadata, AuthorizationPolicy? access)
        {
            // A policy alone goes unnoticed in a host that does not call UseAuthorization; the attribute fails the request.
            return access == null ? metadata : [.. metadata.Where(each => each is not IAllowAnonymous), new AuthorizeAttribute(), access];
        }

        private static IReadOnlyList<Attribute> AttributesOf(ControllerActionDescriptor action)
        {
            return [.. Attribute.GetCustomAttributes(action.ControllerTypeInfo, inherit: true), .. Attribute.GetCustomAttributes(action.MethodInfo, inherit: true)];
        }
    }
}
