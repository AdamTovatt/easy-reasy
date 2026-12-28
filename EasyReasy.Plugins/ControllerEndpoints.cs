using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace EasyReasy.Plugins
{
    /// <summary>What a plugin's controllers become when the host starts: endpoints, where a bad route or action shows, and services in a host that makes them so.</summary>
    internal static class ControllerEndpoints
    {
        private static readonly Type[] _optionsSetups = [typeof(IConfigureOptions<>), typeof(IPostConfigureOptions<>), typeof(IValidateOptions<>)];

        /// <summary>
        /// Refuses a plugin whose controllers would fail the host: routes one request among the endpoints of the controllers of <paramref name="plugin"/>, and throws it all away. The
        /// host builds the endpoints as it starts, where what throws stops it, and what matches requests to them at the first
        /// request, where an unknown route constraint or a name that two have fails every request from then on.
        /// </summary>
        /// <param name="plugin">The plugin.</param>
        /// <param name="services">The host's services with the plugin's among them, none of which is made: <see cref="TrialServices"/>.</param>
        /// <param name="actions">What finishes the plugin's actions.</param>
        /// <param name="hostParts">Where the host looks for controllers, the plugin's among them.</param>
        public static void RequireRoutable(PluginLoadContext plugin, IServiceCollection services, PluginActionProvider actions, ApplicationPartManager hostParts)
        {
            using ServiceProvider provider = TrialServices(plugin, services, actions, hostParts).BuildServiceProvider();
            ApplicationBuilder app = new ApplicationBuilder(provider);
            app.UseRouting();

            // Ends every request here, so that no endpoint is run.
            app.Use((HttpContext context, RequestDelegate next) => Task.CompletedTask);
            app.UseEndpoints(endpoints => endpoints.MapControllers());

            DefaultHttpContext request = new DefaultHttpContext { RequestServices = provider };
            request.Request.Method = HttpMethods.Get;
            request.Request.Path = "/api/plugins";

            // Nothing in it waits: routing is done in memory.
            app.Build()(request).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Registers the controllers of <paramref name="plugin"/> where the host has MVC take controllers from the services:
        /// <c>AddControllersAsServices</c> registers only those known when it is called.
        /// </summary>
        public static void AddAsServices(PluginLoadContext plugin, IServiceCollection services, ApplicationPartManager hostParts)
        {
            if (services.LastOrDefault(service => service.ServiceType == typeof(IControllerActivator))?.ImplementationType != typeof(ServiceBasedControllerActivator))
            {
                return;
            }

            ControllerFeature found = new ControllerFeature();
            PartsOf(plugin, hostParts).PopulateFeature(found);
            foreach (TypeInfo controller in found.Controllers)
            {
                services.TryAddTransient(controller, controller);
            }
        }

        /// <summary>Where only the controllers of <paramref name="plugin"/> are, found as the host finds its own.</summary>
        private static ApplicationPartManager PartsOf(PluginLoadContext plugin, ApplicationPartManager hostParts)
        {
            ApplicationPartManager parts = new ApplicationPartManager();
            foreach (AssemblyPart part in hostParts.ApplicationParts.OfType<AssemblyPart>().Where(part => AssemblyLoadContext.GetLoadContext(part.Assembly) == plugin))
            {
                parts.ApplicationParts.Add(part);
            }

            foreach (IApplicationFeatureProvider provider in hostParts.FeatureProviders)
            {
                parts.FeatureProviders.Add(provider);
            }

            return parts;
        }

        /// <summary>
        /// The framework's own services for controllers, set up by the host's options where those are objects already, as
        /// <c>Configure&lt;RouteOptions&gt;</c> makes them. Of the rest of <paramref name="services"/>, those that actions take as
        /// parameters are there to be seen, or they would be read from the body, and none can be made: a second one of a
        /// host's singletons could open a file or a port twice.
        /// </summary>
        private static ServiceCollection TrialServices(PluginLoadContext plugin, IServiceCollection services, PluginActionProvider actions, ApplicationPartManager hostParts)
        {
            ApplicationPartManager parts = PartsOf(plugin, hostParts);
            ServiceCollection trial = new ServiceCollection();
            trial.AddSingleton(parts);
            trial.AddSingleton(new DiagnosticListener("EasyReasy.Plugins"));
            trial.AddLogging();
            trial.AddControllers();
            trial.AddSingleton<IActionDescriptorProvider>(actions);

            HashSet<Type> own = trial.Select(service => service.ServiceType).ToHashSet();
            HashSet<Type> taken = parts.ApplicationParts.OfType<AssemblyPart>().SelectMany(part => ParameterTypesIn(part.Assembly)).ToHashSet();
            foreach (ServiceDescriptor service in services.Where(service => !service.IsKeyedService))
            {
                if (IsOptionsSetup(service.ServiceType))
                {
                    if (service.ImplementationInstance != null)
                    {
                        trial.Add(service);
                    }
                }
                else if (taken.Contains(service.ServiceType) && !own.Contains(service.ServiceType))
                {
                    trial.Add(Unmakeable(service));
                }
            }

            return trial;
        }

        private static bool IsOptionsSetup(Type type)
        {
            return type.IsGenericType && _optionsSetups.Contains(type.GetGenericTypeDefinition());
        }

        /// <summary>What the methods in <paramref name="assembly"/> take, and for a generic type its definition too, which it may be registered as.</summary>
        private static IEnumerable<Type> ParameterTypesIn(Assembly assembly)
        {
            return assembly.GetTypes()
                .SelectMany(type => type.GetMethods())
                .SelectMany(method => method.GetParameters())
                .Select(parameter => parameter.ParameterType)
                .SelectMany(type => type.IsGenericType ? new[] { type, type.GetGenericTypeDefinition() } : [type]);
        }

        private static ServiceDescriptor Unmakeable(ServiceDescriptor service)
        {
            // An open generic takes no factory. Only an action would ask for it, and none is run.
            return service.ServiceType.IsGenericTypeDefinition
                ? service
                : ServiceDescriptor.Describe(service.ServiceType, provider => throw NotMade(service), service.Lifetime);
        }

        private static InvalidOperationException NotMade(ServiceDescriptor service)
        {
            return new InvalidOperationException($"{service.ServiceType} is not made to try a plugin's controllers.");
        }
    }
}
