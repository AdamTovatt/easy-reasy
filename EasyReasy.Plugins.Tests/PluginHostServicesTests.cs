using System.Reflection;
using EasyReasy.Plugins.Tests.TestUtilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Catalog = EasyReasy.Plugins.PluginCatalog<string, System.Collections.Generic.IReadOnlyList<string>>;
using Registration = System.Action<Microsoft.Extensions.DependencyInjection.IServiceCollection>;

namespace EasyReasy.Plugins.Tests
{
    /// <summary>What a plugin may do to the services the host has registered: add to those that take several, and nothing else.</summary>
    [TestClass]
    public sealed class PluginHostServicesTests : IDisposable
    {
        private const string Clock = "System.TimeProvider";
        private const string TypedClient = "typed http client";
        private const string KeyedServices = "keyed services";

        private const string BareHost = "a host with nothing of its own";
        private const string OwnHost = "a host with services of its own";
        private const string SameHost = "a host that has registered the same";

        /// <summary>What a plugin must not do, by name, and the reason it is given.</summary>
        private static readonly IReadOnlyDictionary<string, (Registration Do, string Reason)> Refused = new Dictionary<string, (Registration Do, string Reason)>
        {
            ["Replace"] = (services => services.Replace(ServiceDescriptor.Singleton<TimeProvider>(new OtherClock())), Removes(Clock)),
            ["Remove"] = (services => services.RemoveAt(IndexOfClock(services)), Removes(Clock)),
            ["RemoveAll"] = (services => services.RemoveAll<IHostedService>(), Removes("Microsoft.Extensions.Hosting.IHostedService")),
            ["ClearProviders"] = (services => services.AddLogging(logging => logging.ClearProviders()), Removes("Microsoft.Extensions.Logging.ILoggerProvider")),
            ["set in place"] = (services => services[IndexOfClock(services)] = ServiceDescriptor.Singleton<TimeProvider>(new OtherClock()), Removes(Clock)),
            ["the host's own again"] = (services => ((ICollection<ServiceDescriptor>)services).Add(services[IndexOfClock(services)]), Repeats(Clock)),
            ["another order"] = (MoveClockToTheEnd, Moves(Clock)),

            ["second Add"] = (services => services.AddSingleton<TimeProvider>(new OtherClock()), Registers(Clock)),
            ["Insert before"] = (services => services.Insert(0, ServiceDescriptor.Singleton<TimeProvider>(new OtherClock())), Registers(Clock)),
            ["the host's class for longer"] = (services => services.AddSingleton<IValidator<Order>, AnyValidator<Order>>(), Registers(typeof(IValidator<Order>).ToString())),
            ["a class of the host's that a later one is used over"] = (services => services.AddSingleton<IShelf, FirstShelf>(), Registers(typeof(IShelf).ToString())),
            ["all of a type at once"] = (services => services.AddSingleton<IEnumerable<IHostedService>>([]), RegistersAll("Microsoft.Extensions.Hosting.IHostedService")),
            ["all of any type at once"] = (services => services.AddSingleton(typeof(IEnumerable<>), typeof(List<>)), RegistersAll("T")),
            ["all of a type under a key at once"] = (services => services.AddKeyedSingleton<IEnumerable<Check>>("first", []), RegistersAll(typeof(Check).ToString(), " (key first)")),
            ["one read as a list and alone"] = (services => services.AddSingleton<IReadBothWays>(new ReadBothWays()), Registers(typeof(IReadBothWays).ToString())),

            ["a key the host has"] = (services => services.AddKeyedSingleton<Check>("first", new OtherCheck()), Registers($"{typeof(Check)} (key first)")),
            ["a key the host has for any"] = (services => services.AddKeyedSingleton<TimeProvider>("utc", new OtherClock()), Registers($"{Clock} (key utc)")),

            ["an open generic of the host's, for a type of the host's"] = (services => services.AddSingleton<IRepository<Check>, OtherRepository<Check>>(), Registers(typeof(IRepository<Check>).ToString())),
            ["an open generic, again"] = (services => services.AddSingleton(typeof(IRepository<>), typeof(OtherRepository<>)), Registers(typeof(IRepository<>).ToString())),
            ["the host's logger"] = (services => services.AddSingleton<ILogger<Order>>(NullLogger<Order>.Instance), Registers(typeof(ILogger<Order>).ToString())),
            ["the host's options"] = (services => services.AddSingleton(Options.Create(new Order())), Registers(typeof(IOptions<Order>).ToString())),
        };

        /// <summary>What plugins ordinarily register, by name.</summary>
        private static readonly IReadOnlyDictionary<string, Registration> Ordinary = new Dictionary<string, Registration>
        {
            [TypedClient] = services => services.AddHttpClient<Client>(),
            ["http client with a handler and defaults"] = services => services.ConfigureHttpClientDefaults(http => http.AddDefaultLogger()).AddHttpClient("mine").AddHttpMessageHandler(() => new Handler()),
            ["options"] = services => services.AddOptions<Settings>().Configure(settings => settings.Name = "mine").Validate(settings => true).ValidateOnStart(),
            ["options of the host's"] = services => services.Configure<Order>(order => { }).PostConfigure<Order>(order => { }),
            ["hosted service"] = services => services.AddHostedService<OtherWork>(),
            ["logging"] = services => services.AddLogging(logging => logging.AddProvider(NullLoggerProvider.Instance).AddConsole().SetMinimumLevel(LogLevel.Warning)),
            ["memory cache"] = services => services.AddMemoryCache(),
            ["validators of its own"] = services => services.AddScoped<IValidator<Settings>, SettingsValidator>(),
            ["one more of a list"] = services => services.TryAddEnumerable(ServiceDescriptor.Singleton<Check, OtherCheck>()),
            [KeyedServices] = services => services.AddKeyedSingleton<Check>("mine", new OtherCheck()).AddKeyedSingleton<Client>("mine"),
            ["authorization"] = services => services.AddAuthorization(options => options.AddPolicy("mine", policy => policy.RequireAuthenticatedUser())).AddSingleton<IAuthorizationHandler, AuthorizationHandlerOfItsOwn>(),
            ["authentication"] = services => services.AddAuthentication().AddCookie("mine"),
            ["health check"] = services => services.AddHealthChecks().AddCheck("mine", () => default),
            ["startup filter"] = services => services.AddSingleton<IStartupFilter, OtherFilter>(),
            ["exception handler"] = services => services.AddExceptionHandler<OtherExceptionHandler>(),
            ["developer page exception filter"] = services => services.AddSingleton<IDeveloperPageExceptionFilter, OtherPageFilter>(),
            ["endpoints in the api description"] = services => services.AddEndpointsApiExplorer(),
            ["cascading value"] = services => services.AddCascadingValue(provider => new Settings()),
            ["problem details"] = services => services.AddProblemDetails(),
            ["signalr"] = services => services.AddSignalR(),
            ["razor pages"] = services => services.AddRazorPages(),
            ["http context"] = services => services.AddHttpContextAccessor(),
        };

        /// <summary>What changes nothing for a host with services of its own, by name, and what tells that the host still gets its own.</summary>
        private static readonly IReadOnlyDictionary<string, (Registration Do, Func<IServiceProvider, object?> Gets)> Harmless = new Dictionary<string, (Registration Do, Func<IServiceProvider, object?> Gets)>
        {
            ["the class the host has"] = (services => services.AddSingleton(typeof(IRepository<>), typeof(Repository<>)), host => host.GetRequiredService<IRepository<Check>>().GetType()),
            ["the class the host has beside an open generic registered after it"] = (services => services.AddSingleton<IRepository<Order>, OrderRepository>(), host => host.GetRequiredService<IRepository<Order>>().GetType()),
            ["the class the host has for a key beside one for any registered after it"] = (services => services.AddKeyedSingleton<TimeProvider, LocalClock>("local"), host => host.GetRequiredKeyedService<TimeProvider>("local").GetType()),
            ["the class the host has for any key"] = (services => services.AddKeyedSingleton<TimeProvider, OtherClock>("mine"), host => host.GetRequiredKeyedService<TimeProvider>("mine").GetType()),
            ["a type the host has only under a key"] = (services => services.AddSingleton(new Settings { Name = "the plugin's" }), host => host.GetRequiredKeyedService<Settings>("any").Name),
        };

        private readonly PluginFolders _folders = new PluginFolders();
        private readonly SampleHost _host = new SampleHost();
        private readonly RecordingLogger _logger = new RecordingLogger();
        private readonly IMvcBuilder _mvc = WebApplication.CreateBuilder().Services.AddControllers();

        public static IEnumerable<object[]> RefusedNames => Refused.Keys.Select(name => new object[] { name });

        public static IEnumerable<object[]> HarmlessNames => Harmless.Keys.Select(name => new object[] { name });

        public static IEnumerable<object[]> OrdinaryNamesAndHosts => Ordinary.Keys.SelectMany(name => new[] { BareHost, OwnHost, SameHost }.Select(host => new object[] { name, host }));

        [TestMethod]
        [DynamicData(nameof(RefusedNames))]
        public void LoadAll_PluginChangingTheHostsServices_IsSkippedNamingTheTypeAndLeavesThemAsTheyWere(string change)
        {
            AddHostServices();

            LoadAllAndAssertSkipped(Refused[change].Do, Refused[change].Reason);
        }

        [TestMethod]
        public void LoadAll_PluginClearingTheHostsServices_IsSkipped()
        {
            LoadAllAndAssertSkipped(services => services.Clear(), Removes(_mvc.Services[0].ServiceType.ToString()));
        }

        [TestMethod]
        public void LoadAll_PluginRemovingOneOfTwoOfTheSameRegistration_IsSkipped()
        {
            ServiceDescriptor shelf = ServiceDescriptor.Singleton<IShelf, FirstShelf>();
            ICollection<ServiceDescriptor> services = _mvc.Services;
            services.Add(shelf);
            services.Add(shelf);

            LoadAllAndAssertSkipped(withPlugin => withPlugin.RemoveAt(withPlugin.IndexOf(shelf) + 1), Removes(typeof(IShelf).ToString()));
        }

        [TestMethod]
        public void Check_PluginChangingTheHostsServices_IsRefused()
        {
            AddHostServices();
            _host.OnServices = Refused["Replace"].Do;
            string folder = _folders.AddSample("sample");

            PluginRefusedException refusal = Assert.ThrowsException<PluginRefusedException>(() => _host.Loader().Check(folder, _mvc));

            Assert.AreEqual(Removes(Clock), refusal.Message);
        }

        [TestMethod]
        public void RegisterOnly_PluginChangingTheHostsServices_IsRefused()
        {
            AddHostServices();
            _host.OnServices = Refused["second Add"].Do;
            string folder = _folders.AddSample("sample");

            PluginRefusedException refusal = Assert.ThrowsException<PluginRefusedException>(() => _host.Loader().RegisterOnly(folder, _mvc.Services));

            Assert.AreEqual(Registers(Clock), refusal.Message);
        }

        [TestMethod]
        [DynamicData(nameof(OrdinaryNamesAndHosts))]
        public void LoadAll_WhatPluginsOrdinarilyRegister_IsLoaded(string registration, string host)
        {
            if (host != BareHost)
            {
                AddHostServices();
            }

            if (host == SameHost)
            {
                AddWhatPluginsRegister();
            }

            LoadAllAndAssertLoaded(Ordinary[registration]);
        }

        [TestMethod]
        [DynamicData(nameof(HarmlessNames))]
        public void LoadAll_RegistrationThatChangesNothingForTheHost_IsLoaded(string registration)
        {
            AddHostServices();

            object? before = Got(Harmless[registration].Gets);

            LoadAllAndAssertLoaded(Harmless[registration].Do);

            Assert.AreEqual(before, Got(Harmless[registration].Gets));
        }

        [TestMethod]
        public void LoadAll_TryAddOfWhatTheHostHas_LeavesTheHostsInUse()
        {
            TimeProvider clock = new OtherClock();
            _mvc.Services.AddSingleton(clock);

            LoadAllAndAssertLoaded(services => services.TryAddSingleton<TimeProvider>(new LocalClock()));

            using ServiceProvider provider = _mvc.Services.BuildServiceProvider();
            Assert.AreSame(clock, provider.GetRequiredService<TimeProvider>());
        }

        /// <summary>A closed one for a type of the plugin's own, which the host cannot be asking for.</summary>
        [TestMethod]
        public void LoadAll_OpenGenericOfTheHostsForATypeOfThePlugins_IsLoaded()
        {
            AddHostServices();

            LoadAllAndAssertLoaded(services =>
            {
                Type own = PluginType(services, "PluginGreeting");
                foreach (Type type in new[] { own, own.MakeArrayType(), typeof(List<>).MakeGenericType(own), typeof(List<>).MakeGenericType(own).MakeArrayType() })
                {
                    services.AddSingleton(typeof(IRepository<>).MakeGenericType(type), typeof(OtherRepository<>).MakeGenericType(type));
                }
            });
        }

        [TestMethod]
        public void LoadAll_AllOfATypeOfThePluginsAtOnce_IsLoaded()
        {
            LoadAllAndAssertLoaded(services =>
            {
                Type own = PluginType(services, "PluginGreeting");
                services.AddSingleton(typeof(IEnumerable<>).MakeGenericType(own), Array.CreateInstance(own, 0));
            });
        }

        [TestMethod]
        public void LoadAll_TypeAControllerOfTheHostsTakesOneOf_IsRefusedThoughAnotherReadsAList()
        {
            _mvc.Services.AddSingleton<Check>().AddSingleton<Checks>();
            _mvc.PartManager.FeatureProviders.Add(new Controllers(typeof(Taker<Check>)));

            LoadAllAndAssertSkipped(services => services.AddSingleton<Check>(new OtherCheck()), Registers(typeof(Check).ToString()));
        }

        [TestMethod]
        public void LoadAll_TypeOnlyAControllerOfTheHostsReadsAsAList_IsLoaded()
        {
            _mvc.Services.AddSingleton<Check>();
            _mvc.PartManager.FeatureProviders.Add(new Controllers(typeof(Taker<IEnumerable<Check>>)));

            LoadAllAndAssertLoaded(services => services.AddSingleton<Check>(new OtherCheck()));
        }

        [TestMethod]
        public void LoadAll_TwoPluginsRegisteringOneSharedType_SkipsTheSecond()
        {
            Registration register = services => services.AddSingleton<Check>(new OtherCheck());

            AssertSecondSkipped(LoadTwo(register, register), Registers(typeof(Check).ToString()));
        }

        [TestMethod]
        public void LoadAll_PluginRemovingAServiceOfOneLoadedBefore_IsSkipped()
        {
            Catalog catalog = LoadTwo(services => services.AddSingleton<Check>(), services => services.RemoveAll<Check>());

            AssertSecondSkipped(catalog, Removes(typeof(Check).ToString()));
        }

        [TestMethod]
        public void LoadAll_PluginReplacingAServiceOfOneLoadedBefore_IsSkipped()
        {
            Catalog catalog = LoadTwo(services => services.AddSingleton<Check>(), services => services.Replace(ServiceDescriptor.Singleton<Check>(new OtherCheck())));

            AssertSecondSkipped(catalog, Removes(typeof(Check).ToString()));
        }

        [TestMethod]
        public void LoadAll_TwoPluginsRegisteringOneOfAListEach_LoadsBoth()
        {
            _mvc.Services.AddSingleton<Checks>();
            Registration register = services => services.AddSingleton<Check>(new OtherCheck());

            AssertLoaded(LoadTwo(register, register), "first", "second");

            using ServiceProvider provider = _mvc.Services.BuildServiceProvider();
            Assert.AreEqual(2, provider.GetRequiredService<Checks>().All.Count());
        }

        /// <summary>Of a type the host has none of, whose reader the first plugin brought: the framework's own, with <c>AddHealthChecks</c>.</summary>
        [TestMethod]
        public void LoadAll_TwoPluginsRegisteringOneOfAListThatPluginsBring_LoadsBoth()
        {
            Registration register = services =>
            {
                services.AddHealthChecks();
                services.AddSingleton(typeof(IHealthCheckPublisher), PluginType(services, "PluginHealthCheckPublisher"));
            };

            AssertLoaded(LoadTwo(register, register), "first", "second");
        }

        [TestMethod]
        public void LoadAll_ListOfATypeAPluginBringsThatOnlyItsOwnClassReads_TakesNoMore()
        {
            Catalog catalog = LoadTwo(
                services => AddTakerOf<IEnumerable<Check>>(shared: false)(services.AddSingleton<Check>()),
                services => services.AddSingleton<Check>(new OtherCheck()));

            AssertSecondSkipped(catalog, Registers(typeof(Check).ToString()));
        }

        /// <summary>Whether the class that reads the list is of the plugin's own assembly or of one it shares with the host.</summary>
        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void LoadAll_ListOnlyAnotherPluginReads_IsNoListOfTheHosts(bool shared)
        {
            _mvc.Services.AddSingleton<Check>();

            Catalog catalog = LoadTwo(AddTakerOf<IEnumerable<Check>>(shared), services => services.AddSingleton<Check>(new OtherCheck()));

            AssertSecondSkipped(catalog, Registers(typeof(Check).ToString()));
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void LoadAll_ListOfTheHostsThatAnotherPluginTakesOneOf_TakesSeveralStill(bool shared)
        {
            _mvc.Services.AddSingleton<Check>().AddSingleton<Checks>();

            Catalog catalog = LoadTwo(AddTakerOf<Check>(shared), services => services.AddSingleton<Check>(new OtherCheck()));

            AssertLoaded(catalog, "first", "second");
        }

        [TestMethod]
        public void LoadAll_ListOfTheHostsThatItTakesOneOfByKey_TakesSeveralStill()
        {
            _mvc.Services.AddSingleton<Check>().AddSingleton<Checks>().AddKeyedSingleton<Check>("first").AddKeyedSingleton<KeyedTaker<Check>>("any");

            LoadAllAndAssertLoaded(services => services.AddSingleton<Check>(new OtherCheck()));
        }

        [TestMethod]
        public void LoadAll_TypeTheHostReadsAsAListByKey_TakesNoMoreWithoutOne()
        {
            _mvc.Services.AddSingleton<Check>().AddKeyedSingleton<KeyedTaker<IEnumerable<Check>>>("any");

            LoadAllAndAssertSkipped(services => services.AddSingleton<Check>(new OtherCheck()), Registers(typeof(Check).ToString()));
        }

        [TestMethod]
        public void LoadAll_HostWhoseControllersCannotBeFound_SkipsThePluginThatNeedsThem()
        {
            _mvc.Services.AddSingleton<Check>();
            _mvc.PartManager.FeatureProviders.Add(new FailingControllers());

            LoadAllAndAssertSkipped(services => services.AddSingleton<Check>(new OtherCheck()), "Its services could not be read: No controllers here.");
        }

        public void Dispose()
        {
            _folders.Dispose();
        }
        private static string Removes(string service)
        {
            return $"It removes the server's service {service}.";
        }

        private static string Moves(string service)
        {
            return $"It moves the server's service {service}.";
        }

        private static string Repeats(string service)
        {
            return $"It repeats the server's service {service}.";
        }

        private static string Registers(string service)
        {
            return $"It registers {service}, which the server or a plugin loaded before it has already.";
        }

        private static string RegistersAll(string type, string key = "")
        {
            return $"It registers System.Collections.Generic.IEnumerable`1[{type}]{key}, which would be used in place of every {type} there is.";
        }

        private static void AssertLoaded(Catalog catalog, params string[] ids)
        {
            Assert.AreEqual(string.Empty, string.Join(Environment.NewLine, catalog.Skipped.Select(plugin => plugin.Reason)));
            CollectionAssert.AreEqual(ids, catalog.Loaded.Select(plugin => plugin.Manifest.Id).ToArray());
        }

        private static void AssertSecondSkipped(Catalog catalog, string reason)
        {
            Assert.AreEqual("first", catalog.Loaded.Single().Manifest.Id);
            Assert.AreEqual(("second", reason), (catalog.Skipped.Single().Id, catalog.Skipped.Single().Reason));
        }

        private static bool IsClock(ServiceDescriptor service)
        {
            return service.ServiceType == typeof(TimeProvider) && !service.IsKeyedService;
        }

        private static int IndexOfClock(IServiceCollection services)
        {
            return services.IndexOf(services.Last(IsClock));
        }

        private static void MoveClockToTheEnd(IServiceCollection services)
        {
            ServiceDescriptor clock = services.Last(IsClock);
            services.Remove(clock);
            services.Insert(services.Count, clock);
        }

        /// <summary>The type <paramref name="name"/> of the plugin whose services are being registered.</summary>
        private static Type PluginType(IServiceCollection services, string name)
        {
            Assembly plugin = services.Last(service => service.ServiceType.Name == "PluginGreeting").ServiceType.Assembly;
            return plugin.GetType($"SamplePlugin.{name}", throwOnError: true)!;
        }

        /// <summary>Adds a class whose constructor takes a <typeparamref name="T"/>, of the plugin's own or <paramref name="shared"/> with the host.</summary>
        private static Registration AddTakerOf<T>(bool shared)
        {
            return services => services.AddSingleton(shared ? typeof(Taker<T>) : PluginType(services, "PluginReader`1").MakeGenericType(typeof(T)));
        }

        private object? Got(Func<IServiceProvider, object?> gets)
        {
            using ServiceProvider provider = _mvc.Services.BuildServiceProvider();
            return gets(provider);
        }

        private Catalog LoadAll()
        {
            return _host.Loader().LoadAll(_folders.Root, _mvc, _logger);
        }

        private void LoadAllAndAssertLoaded(Registration register)
        {
            _host.OnServices = register;
            _folders.AddSample("sample");

            AssertLoaded(LoadAll(), "sample");
        }

        private void LoadAllAndAssertSkipped(Registration register, string reason)
        {
            _host.OnServices = register;
            _folders.AddSample("sample");
            HostState before = new HostState(_mvc);

            Catalog catalog = LoadAll();

            Assert.AreEqual(0, catalog.Loaded.Count, "It was loaded.");
            Assert.AreEqual(reason, catalog.Skipped.Single().Reason);
            before.AssertIsAsItWas();
        }

        /// <summary>Loads two plugins, called first and second, each with a registration of its own.</summary>
        private Catalog LoadTwo(Registration first, Registration second)
        {
            Queue<Registration> registrations = new Queue<Registration>([first, second]);
            _host.OnServices = services => registrations.Dequeue()(services);
            _folders.AddSample("first");
            _folders.AddSample("second");
            return LoadAll();
        }

        /// <summary>
        /// The host's own. Its clock is registered twice, as in a server with one of its own beside the framework's, and what
        /// takes several has a class of the host's.
        /// </summary>
        private void AddHostServices()
        {
            IServiceCollection services = _mvc.Services;
            services.AddSingleton(TimeProvider.System).AddSingleton<TimeProvider>(new OtherClock());
            services.AddKeyedSingleton<TimeProvider, LocalClock>("local").AddKeyedSingleton<TimeProvider, OtherClock>(KeyedService.AnyKey);
            services.AddSingleton<IRepository<Order>, OrderRepository>().AddSingleton(typeof(IRepository<>), typeof(Repository<>));
            services.AddSingleton<IShelf, FirstShelf>().AddSingleton<IShelf, LastShelf>();
            services.AddScoped<IValidator<Order>, AnyValidator<Order>>();
            services.AddKeyedSingleton<Settings>(KeyedService.AnyKey);

            services.AddHostedService<Work>().AddSingleton<IStartupFilter, Filter>().AddExceptionHandler<ExceptionHandler>();
            services.AddSingleton<IDeveloperPageExceptionFilter, PageFilter>().AddCascadingValue(provider => new Order());
            services.AddSingleton<Check>().AddSingleton<Checks>().AddKeyedSingleton<Check>("first");
            services.AddSingleton<IReadBothWays, ReadBothWays>().AddSingleton<ReadsBothWays>();
        }

        private void AddWhatPluginsRegister()
        {
            foreach (Registration register in Ordinary.Where(each => each.Key is not (TypedClient or KeyedServices)).Select(each => each.Value))
            {
                register(_mvc.Services);
            }

            // Of a class and a key of the host's own, which a plugin's never are.
            _mvc.Services.AddHttpClient<HostClient>();
            _mvc.Services.AddKeyedSingleton<Check>("host");
        }

        private interface IRepository<T>
        {
        }

        private interface IValidator<T>
        {
        }

        private interface IReadBothWays
        {
        }

        private interface IShelf
        {
        }

        private sealed class FirstShelf : IShelf
        {
        }

        private sealed class LastShelf : IShelf
        {
        }

        private sealed class Repository<T> : IRepository<T>
        {
        }

        private sealed class OtherRepository<T> : IRepository<T>
        {
        }

        private sealed class OrderRepository : IRepository<Order>
        {
        }

        private sealed class SettingsValidator : IValidator<Settings>
        {
        }

        private sealed class AnyValidator<T> : IValidator<T>
        {
        }

        private sealed class ReadBothWays : IReadBothWays
        {
        }

        private sealed class ReadsBothWays(IEnumerable<IReadBothWays> all, IReadBothWays one)
        {
            public IEnumerable<IReadBothWays> All { get; } = all.Append(one);
        }

        private sealed class Order
        {
        }

        private sealed class Settings
        {
            public string? Name { get; set; }
        }

        private class Check
        {
        }

        private sealed class OtherCheck : Check
        {
        }

        private sealed class Checks(IEnumerable<Check> all)
        {
            public IEnumerable<Check> All { get; } = all;
        }

        private sealed class Client(HttpClient http)
        {
            public HttpClient Http { get; } = http;
        }

        private sealed class HostClient(HttpClient http)
        {
            public HttpClient Http { get; } = http;
        }

        private sealed class Handler : DelegatingHandler
        {
        }

        private sealed class OtherClock : TimeProvider
        {
        }

        private sealed class LocalClock : TimeProvider
        {
        }

        private class Work : BackgroundService
        {
            protected override Task ExecuteAsync(CancellationToken stoppingToken)
            {
                return Task.CompletedTask;
            }
        }

        private sealed class OtherWork : Work
        {
        }

        private sealed class AuthorizationHandlerOfItsOwn : IAuthorizationHandler
        {
            public Task HandleAsync(AuthorizationHandlerContext context)
            {
                return Task.CompletedTask;
            }
        }

        private class Filter : IStartupFilter
        {
            public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
            {
                return next;
            }
        }

        private sealed class OtherFilter : Filter
        {
        }

        private class ExceptionHandler : IExceptionHandler
        {
            public ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
            {
                return ValueTask.FromResult(false);
            }
        }

        private sealed class OtherExceptionHandler : ExceptionHandler
        {
        }

        private class PageFilter : IDeveloperPageExceptionFilter
        {
            public Task HandleExceptionAsync(ErrorContext errorContext, Func<ErrorContext, Task> next)
            {
                return next(errorContext);
            }
        }

        private sealed class OtherPageFilter : PageFilter
        {
        }

        private sealed class Taker<T>(T taken)
        {
            public T Taken { get; } = taken;
        }

        private sealed class KeyedTaker<T>([ServiceKey] T key, [FromKeyedServices("first")] T taken)
        {
            public (T Key, T Taken) Taken { get; } = (key, taken);
        }

        /// <summary>Has MVC take <paramref name="controller"/> for one of the host's controllers.</summary>
        private sealed class Controllers(Type controller) : IApplicationFeatureProvider<ControllerFeature>
        {
            public void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature)
            {
                feature.Controllers.Add(controller.GetTypeInfo());
            }
        }

        private sealed class FailingControllers : IApplicationFeatureProvider<ControllerFeature>
        {
            public void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature)
            {
                throw new InvalidOperationException("No controllers here.");
            }
        }
    }
}
