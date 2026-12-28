using System.Reflection;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace EasyReasy.Plugins
{
    /// <summary>
    /// The types of which a host reads all the services there are, so that one more takes the place of none. How many it has says
    /// nothing: the framework registers a <see cref="TimeProvider"/> that a host adds its own after. For a type of the
    /// assembly of the host's class or of its contract the host says so. For any other, which is mostly the framework's or a
    /// package's that no host would think of naming, constructors tell, as they do for those of the host's other projects.
    /// </summary>
    internal sealed class ListServices
    {
        /// <summary>
        /// Those that ASP.NET Core reads as lists where no class registered shows it: its middleware does so, or a method that makes
        /// the reader, or, for the <see cref="IProblemDetailsWriter"/> MVC registers, a class that comes only with <c>AddProblemDetails</c>.
        /// </summary>
        private static readonly Type[] ReadByTheFramework =
        [
            typeof(IHostedService),
            typeof(IStartupFilter),
            typeof(IExceptionHandler),
            typeof(IDeveloperPageExceptionFilter),
            typeof(IProblemDetailsWriter),
            typeof(IApiDescriptionProvider),
            // Behind AddCascadingValue, and not public.
            .. new[] { typeof(IComponent).Assembly.GetType("Microsoft.AspNetCore.Components.ICascadingValueSupplier") }.OfType<Type>(),
        ];

        private readonly IReadOnlySet<Type> _named;
        private readonly IReadOnlySet<Assembly> _hostsOwn;
        private readonly HashSet<Type> _hostTypes;

        // Seldom needed: most of what a plugin registers is of types the host has none of.
        private readonly Lazy<HashSet<Type>> _hostLists;

        /// <param name="host">The host's services before any plugin is loaded.</param>
        /// <param name="named">The types the host says it reads all services of; an open generic stands for each it can be.</param>
        /// <param name="hostsOwn">The assemblies whose types are lists only when named.</param>
        public ListServices(IEnumerable<ServiceDescriptor> host, IReadOnlySet<Type> named, IReadOnlySet<Assembly> hostsOwn)
        {
            _named = named;
            _hostsOwn = hostsOwn;
            List<ServiceDescriptor> services = host.ToList();
            _hostTypes = services.Select(service => Definition(service.ServiceType)).ToHashSet();
            _hostLists = new Lazy<HashSet<Type>>(() => In(services));
        }

        /// <summary>
        /// Whether all services of <paramref name="type"/> are read. Of a type the host has registered, its own classes tell: one
        /// a plugin has registered, of the framework's as may be, does not decide what the plugins after it may do to the host's.
        /// </summary>
        /// <param name="type">The type of a service.</param>
        /// <param name="services">The services there are, those of the plugins already loaded among them.</param>
        public bool Include(Type type, IReadOnlyCollection<ServiceDescriptor> services)
        {
            Type definition = Definition(type);
            if (_named.Contains(type) || _named.Contains(definition))
            {
                return true;
            }

            return !_hostsOwn.Contains(definition.Assembly) && (_hostTypes.Contains(definition) ? _hostLists.Value : In(services)).Contains(definition);
        }

        /// <summary>The class made for a service, null when it is an object or comes from a method.</summary>
        public static Type? ImplementationOf(ServiceDescriptor service)
        {
            return service.IsKeyedService ? service.KeyedImplementationType : service.ImplementationType;
        }

        /// <summary>The open generic <paramref name="type"/> is of, or itself.</summary>
        public static Type Definition(Type type)
        {
            return type.IsGenericType ? type.GetGenericTypeDefinition() : type;
        }

        /// <summary>Whether a service of <paramref name="type"/> is all of another type.</summary>
        public static bool IsList(Type type)
        {
            return Definition(type) == typeof(IEnumerable<>);
        }

        /// <summary>
        /// The types, open where generic, that a constructor takes all of, as an <see cref="IEnumerable{T}"/>, and none takes one
        /// of: those of the classes in <paramref name="services"/> and of the controllers, but for classes from plugins' own
        /// assemblies. What a constructor takes by key says nothing of the services without one.
        /// </summary>
        private static HashSet<Type> In(IReadOnlyCollection<ServiceDescriptor> services)
        {
            List<Type> taken = services
                .Select(ImplementationOf)
                .OfType<Type>()
                .Concat(ControllersIn(services))
                .Distinct()
                .Where(type => !PluginLoadContext.IsOfAPlugin(type.Assembly))
                .SelectMany(type => type.GetConstructors())
                .SelectMany(constructor => constructor.GetParameters())
                .Where(parameter => !parameter.IsDefined(typeof(FromKeyedServicesAttribute), inherit: true) && !parameter.IsDefined(typeof(ServiceKeyAttribute), inherit: true))
                .Select(parameter => parameter.ParameterType)
                .ToList();

            HashSet<Type> lists = taken.Where(IsList).Select(type => Definition(type.GetGenericArguments()[0])).ToHashSet();
            lists.ExceptWith(taken.Where(type => !IsList(type)).Select(Definition));
            lists.UnionWith(ReadByTheFramework);
            return lists;
        }

        /// <summary>The controllers MVC makes, which are services only in a host that has them so.</summary>
        private static IEnumerable<Type> ControllersIn(IEnumerable<ServiceDescriptor> services)
        {
            ControllerFeature found = new ControllerFeature();
            object? parts = services.LastOrDefault(service => service.ServiceType == typeof(ApplicationPartManager))?.ImplementationInstance;
            (parts as ApplicationPartManager)?.PopulateFeature(found);
            return found.Controllers;
        }
    }
}
