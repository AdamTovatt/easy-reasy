using EasyReasy.Plugins.Tests.TestUtilities;
using Microsoft.Extensions.DependencyInjection;

namespace EasyReasy.Plugins.Tests
{
    /// <summary>Having a plugin only register what it adds, as a child process does.</summary>
    [TestClass]
    public sealed class PluginRegisterOnlyTests : IDisposable
    {
        private readonly PluginFolders _folders = new PluginFolders();
        private readonly SampleHost _host = new SampleHost();
        private readonly ServiceCollection _services = new ServiceCollection();

        [TestMethod]
        public void RegisterOnly_Plugin_AnswersWhatItRegisteredAndLeavesTheServicesAsTheyWere()
        {
            string folder = _folders.AddSample("sample");
            _host.OnPrepare = plugin => Assert.Fail("It was prepared.");
            _services.AddLogging();
            ServiceDescriptor[] services = _services.ToArray();

            RegisteredPlugin<string, IReadOnlyList<string>> plugin = _host.Loader().RegisterOnly(folder, _services);

            Assert.AreEqual(("sample", "hello"), (plugin.Manifest.Id, plugin.Registrations.Single()));
            CollectionAssert.AreEqual(services, _services.ToArray());
        }

        [TestMethod]
        public void RegisterOnly_PluginWithBrokenControllers_RegistersAllTheSame()
        {
            string folder = _folders.AddWithController("{broken");

            Assert.AreEqual(0, _host.Loader().RegisterOnly(folder, _services).Registrations.Count);
        }

        [TestMethod]
        public void RegisterOnly_PluginWithoutAServerAssembly_IsRefusedWithTheReason()
        {
            string uiOnly = _folders.Add("ui-only", PluginFolders.Manifest("ui-only"));

            Assert.AreEqual($"The plugin in {uiOnly} has no server assembly.", RefusalOf(uiOnly));
        }

        [TestMethod]
        public void RegisterOnly_PluginThatCannotBeRead_IsRefusedWithTheReason()
        {
            Assert.AreEqual("There is no such folder.", RefusalOf(_folders.InHome("missing")));
        }

        public void Dispose()
        {
            _folders.Dispose();
        }

        private string RefusalOf(string folder)
        {
            return Assert.ThrowsException<PluginRefusedException>(() => _host.Loader().RegisterOnly(folder, _services)).Message;
        }
    }
}
