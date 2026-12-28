using System.Data.Common;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using EasyReasy.EnvironmentVariables;
using EasyReasy.Plugins.Tests.TestUtilities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Constraints;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SampleContract;

namespace EasyReasy.Plugins.Tests
{
    /// <summary>Loading plugins, and that one that cannot be loaded leaves nothing behind.</summary>
    [TestClass]
    public sealed class PluginLoaderTests : IDisposable
    {
        private readonly PluginFolders _folders = new PluginFolders();
        private readonly SampleHost _host = new SampleHost();
        private readonly RecordingLogger _logger = new RecordingLogger();
        private readonly IMvcBuilder _mvc = WebApplication.CreateBuilder().Services.AddControllers();

        [TestMethod]
        public void LoadAll_Plugins_AreLoadedInOrderOfId()
        {
            _folders.Add("1", PluginFolders.Manifest("c"));
            _folders.Add("2", PluginFolders.Manifest("a"));
            _folders.Add("3", PluginFolders.Manifest("b"));

            CollectionAssert.AreEqual(new[] { "a", "b", "c" }, LoadAll().Loaded.Select(plugin => plugin.Manifest.Id).ToList());
        }

        [TestMethod]
        public void LoadAll_TwoFoldersWithOneId_LoadsNeither()
        {
            string first = _folders.Add("one", PluginFolders.Manifest("images"));
            string second = _folders.Add("two", PluginFolders.Manifest("images", api: 99));
            _folders.Add("three", PluginFolders.Manifest("markdown"));

            PluginCatalog<string, IReadOnlyList<string>> catalog = LoadAll();

            Assert.AreEqual("markdown", catalog.Loaded.Single().Manifest.Id);
            CollectionAssert.AreEqual(
                new[] { (first, $"The plugin in {second} has the id images too."), (second, $"The plugin in {first} has the id images too.") },
                catalog.Skipped.Select(plugin => (plugin.Folder, plugin.Reason)).ToList());
        }

        [TestMethod]
        [DataRow(null)]
        [DataRow(" ")]
        public void LoadAll_NoPluginsFolder_LoadsNoneAndSaysNothing(string? folder)
        {
            Assert.AreEqual(0, _host.Loader().LoadAll(folder, _mvc, _logger).Loaded.Count);
            Assert.AreEqual(0, _logger.Messages.Count);
        }

        [TestMethod]
        public void LoadAll_PluginsFolderThatCannotBeRead_LoadsNoneAndLogsIt()
        {
            Assert.AreEqual(0, _host.Loader().LoadAll(_folders.InHome("missing"), _mvc, _logger).Loaded.Count);

            StringAssert.StartsWith(_logger.Messages.Single(), "Error: No plugins are loaded: SAMPLE_PLUGINS, ");
        }

        [TestMethod]
        public void LoadAll_InvalidManifest_IsSkippedAndLoggedBesideTheRest()
        {
            string folder = _folders.Add("images", PluginFolders.Manifest("images", api: 99));
            _folders.Add("markdown", PluginFolders.Manifest("markdown"));

            PluginCatalog<string, IReadOnlyList<string>> catalog = LoadAll();

            SkippedPlugin skipped = catalog.Skipped.Single();
            Assert.AreEqual((folder, "images", "Test images", "1.2.3"), (skipped.Folder, skipped.Id, skipped.Name, skipped.Version));
            Assert.AreEqual("markdown", catalog.Loaded.Single().Manifest.Id);
            Assert.IsTrue(_logger.Messages.Contains($"Error: Skipped the plugin in {folder}: {skipped.Reason}"));
        }

        [TestMethod]
        public void LoadAll_ServerAssembly_AddsItsServicesControllersAndRegistrations()
        {
            _folders.AddSample("sample");

            LoadedPlugin<string, IReadOnlyList<string>> plugin = LoadAll().Loaded.Single();

            Assert.AreEqual($"Information: Loaded the plugin sample 1.2.3 from {plugin.Manifest.Folder}.", _logger.Messages.Single());
            Assert.AreEqual("hello", plugin.Registrations!.Single());
            Assert.IsTrue(_mvc.Services.Any(descriptor => descriptor.ServiceType.Name == "PluginGreeting"));
            Assert.IsTrue(_mvc.PartManager.ApplicationParts.Any(part => part.Name == "SamplePlugin"));
        }

        [TestMethod]
        public void LoadAll_ServerAssembly_RunsWithItsOwnPackages()
        {
            _folders.AddSample("sample");

            LoadAll();

            // The version SamplePlugin.csproj references, not the one the tests do.
            Assert.AreEqual("PluginGreeting { OwnPackageVersion = 1.4.1.0 }", Greeting().ImplementationInstance!.ToString());
            Assert.AreNotEqual(new Version(1, 4, 1, 0), typeof(VariableName).Assembly.GetName().Version);
        }

        [TestMethod]
        public void LoadAll_AssemblyTheHostSharesToo_IsTheHostsWhateverThePluginBrings()
        {
            _folders.AddSample("sample");
            SampleHost host = new SampleHost { Shared = ["EasyReasy.EnvironmentVariables"] };

            host.Loader().LoadAll(_folders.Root, _mvc, _logger);

            string hostsVersion = typeof(VariableName).Assembly.GetName().Version!.ToString();
            Assert.AreEqual($"PluginGreeting {{ OwnPackageVersion = {hostsVersion} }}", Greeting().ImplementationInstance!.ToString());
        }

        [TestMethod]
        public void LoadAll_PluginBringingSharedAssemblies_StillGetsTheHosts()
        {
            // Without its deps.json every library in its folder is one it could load.
            string folder = _folders.AddSample("sample");
            File.Delete(Path.Combine(folder, "SamplePlugin.deps.json"));
            foreach (Assembly shared in new[] { typeof(ISamplePlugin).Assembly, typeof(IServiceCollection).Assembly })
            {
                File.Copy(shared.Location, Path.Combine(folder, Path.GetFileName(shared.Location)));
            }

            Assert.AreEqual(string.Empty, string.Join(" ", LoadAll().Skipped.Select(plugin => plugin.Reason)));
        }

        [UnixTestMethod]
        public void LoadAll_PluginWithANativeLibrary_LoadsItFromItsFolder()
        {
            // One of the runtime's under a name only this plugin has, where its deps.json says: a place the system would not look in.
            string extension = OperatingSystem.IsMacOS() ? "dylib" : "so";
            string native = $"runtimes/{RuntimeInformation.RuntimeIdentifier}/native/libplugins_own.{extension}";
            string folder = _folders.AddSample("sample");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(folder, native))!);
            File.Copy(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), $"libSystem.Native.{extension}"), Path.Combine(folder, native));

            string depsPath = Path.Combine(folder, "SamplePlugin.deps.json");
            JsonNode deps = JsonNode.Parse(File.ReadAllText(depsPath))!;
            deps["targets"]!.AsObject().Single().Value!.AsObject()["Native/1.0.0"] = new JsonObject
            {
                ["runtimeTargets"] = new JsonObject { [native] = new JsonObject { ["rid"] = RuntimeInformation.RuntimeIdentifier, ["assetType"] = "native" } },
            };
            deps["libraries"]!["Native/1.0.0"] = new JsonObject { ["type"] = "package", ["serviceable"] = false, ["sha512"] = string.Empty };
            File.WriteAllText(depsPath, deps.ToJsonString());

            LoadAll();

            Assert.IsTrue(NativeLibrary.TryLoad("plugins_own", Greeting().ServiceType.Assembly, null, out _));
            Assert.IsFalse(NativeLibrary.TryLoad("plugins_own", typeof(PluginLoaderTests).Assembly, null, out _));
        }

        [TestMethod]
        public void LoadAll_TwoPluginsAddingTheSameFrameworkServices_LeavesOneOfEach()
        {
            _folders.AddSample("first");
            _folders.AddSample("second");

            Assert.AreEqual(2, LoadAll().Loaded.Count);

            _mvc.Services.AddHttpClient("the host's, after the plugins'");
            Assert.AreEqual(1, _mvc.Services.Count(descriptor => descriptor.ServiceType == typeof(IHttpClientFactory)));
        }

        [TestMethod]
        public void LoadAll_PluginWhoseRegistrationThrows_LeavesNothingOfItBehind()
        {
            PluginFolders.Write(_folders.AddSample("failing"), "fail-registration", string.Empty);

            LoadAllAndAssertSkippedAlone("Registering its services failed: It was told to fail.");
        }

        [TestMethod]
        public void LoadAll_ServerAssembly_GivesTheHostItsManifestInEveryStep()
        {
            string folder = _folders.AddSample("sample");
            PluginManifest<string> expected = new PluginManifest<string>(new PluginIdentity("sample", "Test sample", "1.2.3", folder), Path.Combine(folder, PluginFolders.SampleAssembly), "none");
            List<object> given = new List<object>();
            _host.OnReadSection = given.Add;
            _host.OnRegister = given.Add;
            _host.OnPrepare = plugin => given.Add(plugin.Manifest);

            LoadAll();

            CollectionAssert.AreEqual(new object[] { expected.Identity, expected, expected }, given);
        }

        [TestMethod]
        public void LoadAll_ReadSectionThrows_SkipsThatPluginAloneWithTheReason()
        {
            _folders.AddSample("failing");
            _host.OnReadSection = identity => FailIfFailing(identity.Id);

            LoadAllAndAssertSkippedAlone("Its plugin.json could not be read: The database is locked.");
        }

        [TestMethod]
        public void LoadAll_ReadSectionRefuses_GivesItsMessageAloneAsTheReason()
        {
            _folders.AddSample("failing");
            _host.OnReadSection = identity => RefuseIfFailing(identity.Id);

            LoadAllAndAssertSkippedAlone("Not this one.");
        }

        [TestMethod]
        public void LoadAll_RegisterThrows_SkipsThatPluginAloneWithTheReason()
        {
            _folders.AddSample("failing");
            _host.OnRegister = manifest => FailIfFailing(manifest.Id);

            LoadAllAndAssertSkippedAlone("Registering its services failed: The database is locked.");
            Assert.IsInstanceOfType<DatabaseLockedException>(_logger.Exceptions.First());
        }

        [TestMethod]
        public void LoadAll_RegisterRefuses_GivesItsMessageAloneAsTheReason()
        {
            _folders.AddSample("failing");
            _host.OnRegister = manifest => RefuseIfFailing(manifest.Id);

            LoadAllAndAssertSkippedAlone("Not this one.");
        }

        [TestMethod]
        public void LoadAll_PrepareThrows_SkipsThatPluginAloneWithTheReason()
        {
            _folders.AddSample("failing");
            _host.OnPrepare = plugin => FailIfFailing(plugin.Manifest.Id);

            LoadAllAndAssertSkippedAlone("It could not be prepared: The database is locked.");
            Assert.IsInstanceOfType<DatabaseLockedException>(_logger.Exceptions.First());
        }

        [TestMethod]
        public void LoadAll_PrepareRefuses_GivesItsMessageAloneAsTheReason()
        {
            _folders.AddSample("failing");
            _host.OnPrepare = plugin => RefuseIfFailing(plugin.Manifest.Id);

            LoadAllAndAssertSkippedAlone("Not this one.");
        }

        [TestMethod]
        public void LoadAll_PluginThatCannotBeLoaded_IsNotPrepared()
        {
            _folders.AddWithController("{broken");
            List<string> prepared = new List<string>();
            _host.OnPrepare = plugin => prepared.Add(plugin.Manifest.Id);

            LoadAllAndAssertSkippedAlone("Its controllers could not be built: ");

            Assert.AreEqual("z-after", prepared.Single());
        }

        [TestMethod]
        [DataRow(0)]
        [DataRow(2)]
        public void LoadAll_AssemblyWithoutExactlyOneEntry_IsSkipped(int entries)
        {
            _folders.AddEmitted(assembly =>
            {
                assembly.AddUnfinishedEntry();
                assembly.AddInternalEntry();
                for (int index = 0; index < entries; index++)
                {
                    assembly.AddEntry($"Entry{index}");
                }
            });

            LoadAllAndAssertSkippedAlone($"Its server assembly must hold one public class implementing ISamplePlugin; it holds {entries}.");
        }

        [TestMethod]
        public void LoadAll_EntryWhoseConstructorThrows_IsSkippedWithWhatItThrew()
        {
            _folders.AddEmitted(assembly => assembly.AddThrowingEntry("It was told to fail."));

            LoadAllAndAssertSkippedAlone("Registering its services failed: It was told to fail.");
        }

        [TestMethod]
        public void LoadAll_AssemblyThatIsNone_IsSkipped()
        {
            PluginFolders.Write(_folders.Add("broken", PluginFolders.Manifest("broken", "broken.dll")), "broken.dll", "no assembly");

            LoadAllAndAssertSkippedAlone("Its server assembly could not be loaded: ");
        }

        [TestMethod]
        public void LoadAll_TypeWhoseBaseIsMissing_IsSkipped()
        {
            // Not one the entry needs, but the host looks through every type for controllers as it starts.
            _folders.AddEmitted(assembly =>
            {
                assembly.AddEntry("Entry");
                assembly.AddInternalTypeWithAMissingBase();
            });

            LoadAllAndAssertSkippedAlone("Its server assembly could not be loaded: Could not load file or assembly 'Missing,");
        }

        [TestMethod]
        [DataRow("SampleContract", "It needs SampleContract 99.0.0.0, and this server has 2.0.0.0.")]
        [DataRow("Microsoft.AspNetCore.Mvc.Core", "Its server assembly could not be loaded: Could not load file or assembly 'Microsoft.AspNetCore.Mvc.Core, Version=99.0.0.0")]
        public void LoadAll_AssemblyBuiltAgainstALaterSharedOne_IsSkippedBeforeAnyOfItRuns(string shared, string reason)
        {
            _folders.AddEmitted(assembly =>
            {
                assembly.AddThrowingEntry("It ran.");
                assembly.AddUseOf(shared, new Version(99, 0, 0, 0));
            });

            // The runtime's own refusal but for the contract, whose 2.0.0.0 (SampleContract.csproj) lies beside the tests, where the
            // test runner's handler finds it.
            LoadAllAndAssertSkippedAlone(reason);
        }

        [TestMethod]
        public void LoadAll_OwnPackageBuiltAgainstALaterContract_IsSkippedBeforeAnyOfItRuns()
        {
            string folder = _folders.AddEmitted(assembly =>
            {
                assembly.AddThrowingEntry("It ran.");
                assembly.AddUseOf("OwnPackage", new Version(1, 0, 0, 0));
            });
            EmittedPlugin.Write(Path.Combine(folder, "OwnPackage.dll"), assembly => assembly.AddUseOf("SampleContract", new Version(99, 0, 0, 0)));

            LoadAllAndAssertSkippedAlone("It needs SampleContract 99.0.0.0, and this server has 2.0.0.0.");
        }

        [TestMethod]
        public void LoadAll_ServiceWithAMissingDependency_IsSkipped()
        {
            PluginFolders.Write(_folders.AddSample("sample"), "add-needy-service", string.Empty);

            LoadAllAndAssertSkippedAlone("One of its services cannot be made: Unable to resolve service for type 'SamplePlugin.NeedyService+IMissing'");
        }

        [TestMethod]
        public void LoadAll_HostServiceWhoseDependencyIsRegisteredLater_IsNotThePluginsFailure()
        {
            _mvc.Services.AddSingleton<UsesALateService>();
            _folders.AddSample("sample");

            Assert.AreEqual("sample", LoadAll().Loaded.Single().Manifest.Id);
        }

        [TestMethod]
        public void LoadAll_PluginServiceMadeFromOneThatUsesTheCatalog_IsLoadedAndGetsTheCatalog()
        {
            AddServiceUsingTheCatalog();

            PluginCatalog<string, IReadOnlyList<string>> catalog = LoadAll();

            Assert.AreEqual("sample", catalog.Loaded.Single().Manifest.Id);
            using ServiceProvider provider = _mvc.Services.BuildServiceProvider();
            Assert.AreSame(catalog, provider.GetRequiredService<UsesTheCatalog>().Catalog);
        }

        [TestMethod]
        public void Check_PluginServiceMadeFromOneThatUsesTheCatalog_LoadsItAndRegistersNothing()
        {
            string folder = AddServiceUsingTheCatalog();
            ServiceDescriptor[] before = _mvc.Services.ToArray();

            _host.Loader().Check(folder, _mvc);

            CollectionAssert.AreEqual(before, _mvc.Services.ToArray());
        }

        [TestMethod]
        public void LoadAll_CatalogAskedForWhilePluginsLoad_IsRefusedWithTheReason()
        {
            _host.OnPrepare = plugin =>
            {
                using ServiceProvider provider = _mvc.Services.BuildServiceProvider();
                _ = provider.GetRequiredService<PluginCatalog<string, IReadOnlyList<string>>>();
            };
            _folders.AddSample("sample");

            Assert.AreEqual("It could not be prepared: The catalog of plugins is made once they are loaded.", LoadAll().Skipped.Single().Reason);
        }

        [TestMethod]
        public void LoadAll_SingletonThatUsesAScopedService_IsSkipped()
        {
            _host.OnServices = services => services.AddScoped<Scoped>().AddSingleton<UsesAScopedService>();
            _folders.AddSample("sample");

            LoadAllAndAssertSkippedAlone("One of its services cannot be made: Cannot consume scoped service");
        }

        [TestMethod]
        public void LoadAll_ControllerThatCannotBeMadeInAHostWhoseControllersAreServices_IsSkipped()
        {
            _mvc.AddControllersAsServices();
            _host.OnServices = services => services.Remove(services.Single(service => service.ServiceType.Name == "PluginGreeting"));
            _folders.AddSample("sample");

            LoadAllAndAssertSkippedAlone("One of its services cannot be made: Unable to resolve service for type 'SamplePlugin.PluginGreeting'");
        }

        [TestMethod]
        public void LoadAll_ControllersThatCannotBeFoundInAHostWhoseControllersAreServices_AreSkipped()
        {
            _mvc.AddControllersAsServices();
            _folders.AddEmitted(assembly =>
            {
                assembly.AddEntry("Entry");
                assembly.AddTypeWithAMissingAttribute();
            });

            LoadAllAndAssertSkippedAlone("Its controllers could not be built: Could not load file or assembly 'Missing,");
        }

        /// <summary>MVC makes them itself, at a request, so what they need may be registered after the plugins are loaded.</summary>
        [TestMethod]
        public void LoadAll_ControllerThatCannotBeMadeInAHostWhoseControllersAreNoServices_IsLoaded()
        {
            _host.OnServices = services => services.Remove(services.Single(service => service.ServiceType.Name == "PluginGreeting"));
            _folders.AddSample("sample");

            Assert.AreEqual(1, LoadAll().Loaded.Count);
        }

        [TestMethod]
        public void LoadAll_ControllerThePluginRegistersInAHostWhoseControllersAreServices_StaysAsItRegisteredIt()
        {
            _mvc.AddControllersAsServices();
            _host.OnServices = services =>
            {
                Type controller = services.Single(service => service.ServiceType.Name == "PluginGreeting").ServiceType.Assembly.GetType("SamplePlugin.GreetingController", throwOnError: true)!;
                services.AddSingleton(controller);
            };
            _folders.AddSample("sample");

            LoadAll();

            Assert.AreEqual(ServiceLifetime.Singleton, _mvc.Services.Single(service => service.ServiceType.Name == "GreetingController").Lifetime);
        }

        [TestMethod]
        public void LoadAll_HostWithoutEndpointRouting_IsSkipped()
        {
            _mvc.AddMvcOptions(options => options.EnableEndpointRouting = false);
            _folders.AddSample("sample");

            LoadAllAndAssertSkippedAlone("Its controllers could not be built: Plugins' controllers need endpoint routing");
        }

        [TestMethod]
        public void LoadAll_ActionTakingAnOpenGenericServiceOfTheHosts_IsLoaded()
        {
            // Two that come from the body, which no action may have, where the service is not known.
            _mvc.Services.AddSingleton(typeof(IObserver<>), typeof(Observer<>));
            _folders.AddEmitted(AddActionTakingTwoObservers);

            Assert.AreEqual(1, LoadAll().Loaded.Count);
        }

        [TestMethod]
        public void LoadAll_ActionTakingAServiceTheHostHasOnlyUnderAKey_IsSkipped()
        {
            _mvc.Services.AddKeyedSingleton<IObserver<string>, Observer<string>>("key");
            _folders.AddEmitted(AddActionTakingTwoObservers);

            LoadAllAndAssertSkippedAlone("Its controllers could not be built: Action ");
        }

        [TestMethod]
        public void LoadAll_ControllerOnlyTheHostsOwnProviderFinds_IsTriedToo()
        {
            _mvc.ConfigureApplicationPartManager(parts => parts.FeatureProviders.Add(new LateGreetingControllerProvider()));
            _host.OnAccessTo = attributes => attributes.OfType<RouteAttribute>().Any(route => route.Template == "late") ? throw new DatabaseLockedException() : null;
            _folders.AddSample("sample");

            LoadAllAndAssertSkippedAlone("Its controllers could not be built: The database is locked.");
        }

        [TestMethod]
        public void LoadAll_AccessToThrows_SkipsThatPluginAloneWithTheReason()
        {
            _host.OnAccessTo = attributes => attributes.OfType<OpenToAnyoneAttribute>().Any() ? throw new DatabaseLockedException() : null;
            _folders.AddSample("sample");

            LoadAllAndAssertSkippedAlone("Its controllers could not be built: The database is locked.");
        }

        [TestMethod]
        public void LoadAll_ServerAssembly_MakesNoServiceOfTheHostsOrThePlugins()
        {
            List<string> made = new List<string>();
            _mvc.Services.AddSingleton<ILoggerProvider>(services => Made<ILoggerProvider>("log provider"));
            _mvc.Services.AddSingleton<IConfigureOptions<MvcOptions>>(services => Made<IConfigureOptions<MvcOptions>>("options"));
            _mvc.Services.AddSingleton<IActionDescriptorProvider>(services => Made<IActionDescriptorProvider>("action provider"));
            _mvc.Services.AddSingleton<IHostedService>(services => Made<IHostedService>("hosted service"));
            _folders.AddSample("sample");

            Assert.AreEqual(1, LoadAll().Loaded.Count);
            Assert.AreEqual(string.Empty, string.Join(", ", made));

            T Made<T>(string service)
            {
                made.Add(service);
                throw new InvalidOperationException($"Made the {service}.");
            }
        }

        [TestMethod]
        public void LoadAll_RouteConstraintOfTheHosts_IsKnown()
        {
            _mvc.Services.Configure<RouteOptions>(options => options.ConstraintMap["color"] = typeof(AlphaRouteConstraint));
            _folders.AddWithController("{id:color}");

            Assert.AreEqual(1, LoadAll().Loaded.Count);
        }

        [TestMethod]
        public void LoadAll_RouteWithAnUnknownConstraint_IsSkipped()
        {
            _folders.AddWithController("{id:nosuch}");

            LoadAllAndAssertSkippedAlone("Its controllers could not be built: The constraint reference 'nosuch' could not be resolved");
        }

        [TestMethod]
        public void LoadAll_TwoEndpointsOfOneName_IsSkipped()
        {
            _folders.AddEmitted(assembly =>
            {
                assembly.AddEntry("Entry");
                assembly.AddController("one", "OneController", "same");
                assembly.AddController("two", "TwoController", "same");
            });

            LoadAllAndAssertSkippedAlone("Its controllers could not be built: Duplicate endpoint name 'plugins/emitted/same' found");
        }

        public void Dispose()
        {
            _folders.Dispose();
        }

        private PluginCatalog<string, IReadOnlyList<string>> LoadAll()
        {
            return _host.Loader().LoadAll(_folders.Root, _mvc, _logger);
        }

        /// <summary>Has the sample plugin's own registration depend on a service of the host's made from the catalog. Answers its folder.</summary>
        private string AddServiceUsingTheCatalog()
        {
            _mvc.Services.AddSingleton<UsesTheCatalog>();
            _host.OnServices = services => services.AddSingleton<UsesTheHostsService>();
            return _folders.AddSample("sample");
        }

        private ServiceDescriptor Greeting()
        {
            return _mvc.Services.Single(descriptor => descriptor.ServiceType.Name == "PluginGreeting");
        }

        private static void AddActionTakingTwoObservers(EmittedPlugin assembly)
        {
            assembly.AddEntry("Entry");
            assembly.AddControllerTaking(typeof(IObserver<string>), typeof(IObserver<int>));
        }

        private static void FailIfFailing(string id)
        {
            if (id == "failing")
            {
                throw new DatabaseLockedException();
            }
        }

        private static void RefuseIfFailing(string id)
        {
            if (id == "failing")
            {
                throw new PluginRefusedException("Not this one.");
            }
        }

        /// <summary>
        /// Loads the plugins, and asserts that the one there is skipped for a reason starting so and leaves the host as it was but for
        /// the catalog, and that a plugin after it, by id, loads.
        /// </summary>
        private void LoadAllAndAssertSkippedAlone(string reason)
        {
            _folders.Add("z-after", PluginFolders.Manifest("z-after"));
            ServiceDescriptor[] services = _mvc.Services.ToArray();
            ApplicationPart[] parts = _mvc.PartManager.ApplicationParts.ToArray();

            PluginCatalog<string, IReadOnlyList<string>> catalog = LoadAll();

            StringAssert.StartsWith(catalog.Skipped.Single().Reason, reason);
            Assert.IsNotNull(catalog.Skipped.Single().Id);
            Assert.AreEqual("z-after", catalog.Loaded.Single().Manifest.Id);
            CollectionAssert.AreEqual(services, _mvc.Services.Where(service => service.ServiceType != catalog.GetType()).ToArray());
            CollectionAssert.AreEqual(parts, _mvc.PartManager.ApplicationParts.ToArray());
        }

        private sealed class Scoped
        {
        }

        private sealed class UsesAScopedService(Scoped scoped)
        {
            public Scoped Scoped { get; } = scoped;
        }

        private sealed class Observer<T> : IObserver<T>
        {
            public void OnCompleted()
            {
            }

            public void OnError(Exception error)
            {
            }

            public void OnNext(T value)
            {
            }
        }

        private sealed class UsesTheCatalog(PluginCatalog<string, IReadOnlyList<string>> catalog)
        {
            public PluginCatalog<string, IReadOnlyList<string>> Catalog { get; } = catalog;
        }

        private sealed class UsesTheHostsService(UsesTheCatalog service)
        {
            public UsesTheCatalog Service { get; } = service;
        }

        private sealed class UsesALateService(UsesALateService.ILate late)
        {
            public ILate Late { get; } = late;

            public interface ILate
            {
            }
        }

        private sealed class DatabaseLockedException() : DbException("The database is locked.");
    }
}
