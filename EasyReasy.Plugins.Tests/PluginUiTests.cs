using EasyReasy.Plugins.Tests.TestUtilities;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace EasyReasy.Plugins.Tests
{
    /// <summary>What is found of a plugin's web UI as it is loaded, and when the hash in its address changes.</summary>
    [TestClass]
    public sealed class PluginUiTests : IDisposable
    {
        private readonly PluginFolders _folders = new PluginFolders();
        private readonly SampleHost _host = new SampleHost();

        [TestMethod]
        public void LoadAll_PluginWithoutAModule_HasNoUi()
        {
            PluginFolders.Write(_folders.Add("markdown", PluginFolders.Manifest("markdown")), "ui/plugin.css", "a {}");

            Assert.IsNull(LoadAll().Loaded.Single().Ui);
        }

        [TestMethod]
        public void LoadAll_FileOutsideTheUiFolder_LeavesTheUiHashAsItWas()
        {
            string folder = AddUi();
            string before = UiHash();

            PluginFolders.Write(folder, "outside.js", "not the ui's");

            Assert.AreEqual(before, UiHash());
        }

        [TestMethod]
        public void LoadAll_UiFileWithOtherContents_HasAnotherUiHash()
        {
            string folder = AddUi();
            string before = UiHash();

            PluginFolders.Write(folder, "ui/chunks/a", "amore");

            Assert.AreNotEqual(before, UiHash());
        }

        [TestMethod]
        public void LoadAll_UiFileWithAnotherName_HasAnotherUiHash()
        {
            string folder = AddUi();
            string before = UiHash();

            File.Move(Path.Combine(folder, "ui", "chunks", "a"), Path.Combine(folder, "ui", "chunks", "aa"));

            Assert.AreNotEqual(before, UiHash());
        }

        [UnixTestMethod]
        public void LoadAll_UiFolderThatCannotBeRead_IsSkipped()
        {
            string folder = _folders.Add("markdown", PluginFolders.Manifest("markdown"));
            PluginFolders.Write(folder, "ui/plugin.js", "code");
            File.CreateSymbolicLink(Path.Combine(folder, "ui", "dangling"), "nowhere");

            StringAssert.StartsWith(LoadAll().Skipped.Single().Reason, "Its ui folder could not be read: ");
        }

        public void Dispose()
        {
            _folders.Dispose();
        }

        private PluginCatalog<string, IReadOnlyList<string>> LoadAll()
        {
            return _host.Loader().LoadAll(_folders.Root, WebApplication.CreateBuilder().Services.AddControllers(), NullLogger.Instance);
        }

        private string AddUi()
        {
            string folder = _folders.Add("markdown", PluginFolders.Manifest("markdown"));
            PluginFolders.Write(folder, "ui/plugin.js", "code");
            PluginFolders.Write(folder, "ui/chunks/a", "more");
            return folder;
        }

        private string UiHash()
        {
            return LoadAll().Uis.Single().Hash;
        }
    }
}
