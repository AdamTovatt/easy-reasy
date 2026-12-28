using System.Text;
using EasyReasy.Plugins.Tests.TestUtilities;
using SampleContract;

namespace EasyReasy.Plugins.Tests
{
    /// <summary>Finding plugins' folders, and what each says it is.</summary>
    [TestClass]
    public sealed class PluginManifestTests : IDisposable
    {
        private readonly PluginFolders _folders = new PluginFolders();
        private readonly PluginLoader<ISamplePlugin, string, IReadOnlyList<string>> _loader = new SampleHost().Loader();

        [TestMethod]
        public void Read_ValidManifest_TakesEverythingFromIt()
        {
            string folder = _folders.Add("some folder", """{ "id": "my-plugin2", "name": "My plugin", "version": "1.0", "api": 2, "serverAssembly": "server/My.dll", "color": "red", "more": [] }""");
            PluginFolders.Write(folder, "server/My.dll", "no assembly");

            Assert.AreEqual(
                new ReadablePlugin<string>(new PluginManifest<string>(new PluginIdentity("my-plugin2", "My plugin", "1.0", folder), Path.Combine(folder, "server", "My.dll"), "red")),
                _loader.Read(folder));
        }

        [TestMethod]
        public void Read_ManifestStartingWithAByteOrderMark_IsRead()
        {
            string folder = _folders.Add("markdown", null);
            File.WriteAllText(Path.Combine(folder, "plugin.json"), PluginFolders.Manifest("markdown"), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

            Assert.AreEqual(0xEF, File.ReadAllBytes(Path.Combine(folder, "plugin.json"))[0]);
            PluginCandidate<string> candidate = _loader.Read(folder);
            Assert.IsInstanceOfType<ReadablePlugin<string>>(candidate);
            Assert.AreEqual("markdown", candidate.Id);
        }

        [TestMethod]
        [DataRow(null, "no plugin.json")]
        [DataRow("", "could not be read")]
        [DataRow("[]", "not a JSON object")]
        [DataRow("""{ "id": "a", "name": "\ud800", "version": "1", "api": 2 }""", "could not be read")]
        [DataRow("""{ "name": "A", "version": "1", "api": 2 }""", "Its id must be")]
        [DataRow("""{ "id": "", "name": "A", "version": "1", "api": 2 }""", "Its id must be")]
        [DataRow("""{ "id": "My", "name": "A", "version": "1", "api": 2 }""", "Its id must be")]
        [DataRow("""{ "id": "../a", "name": "A", "version": "1", "api": 2 }""", "Its id must be")]
        [DataRow("""{ "id": "a\n", "name": "A", "version": "1", "api": 2 }""", "Its id must be")]
        [DataRow("""{ "id": 7, "name": "A", "version": "1", "api": 2 }""", "Its id must be")]
        [DataRow("""{ "id": "a", "name": "A", "version": "1" }""", "api must")]
        [DataRow("""{ "id": "a", "name": "A", "version": "1", "api": "2" }""", "api must")]
        [DataRow("""{ "id": "a", "name": "A", "version": "1", "api": 1.5 }""", "api must")]
        [DataRow("""{ "id": "a", "api": 3 }""", "api 3, and this server's is 2")]
        [DataRow("""{ "id": "a", "name": " ", "version": "1", "api": 2 }""", "no name")]
        [DataRow("""{ "id": "a", "name": "A", "version": 1, "api": 2 }""", "no version")]
        [DataRow("""{ "id": "a", "name": "A", "version": "1", "api": 2, "serverAssembly": 1 }""", "must be the path")]
        [DataRow("""{ "id": "a", "name": "A", "version": "1", "api": 2, "serverAssembly": "a.dll" }""", "is not there")]
        [DataRow("""{ "id": "a", "name": "A", "version": "1", "api": 2, "serverAssembly": "../a.dll" }""", "outside")]
        [DataRow("""{ "id": "a", "name": "A", "version": "1", "api": 2, "serverAssembly": "/etc/passwd" }""", "outside")]
        [DataRow("""{ "id": "a", "name": "A", "version": "1", "api": 2, "serverAssembly": "a\u0000" }""", "could not be read")]
        public void Read_InvalidManifest_SaysWhy(string? manifest, string because)
        {
            StringAssert.Contains(ReasonOf(_loader.Read(_folders.Add("plugin", manifest))), because);
        }

        [TestMethod]
        public void Read_ServerAssemblyInAFolderWhoseNameStartsWithDots_IsInsideThePluginsFolder()
        {
            string folder = _folders.Add("plugin", PluginFolders.Manifest("plugin", "..server/My.dll"));
            PluginFolders.Write(folder, "..server/My.dll", "no assembly");

            Assert.IsInstanceOfType<ReadablePlugin<string>>(_loader.Read(folder));
        }

        [TestMethod]
        public void Read_MissingFolder_SaysSo()
        {
            Assert.AreEqual("There is no such folder.", ReasonOf(_loader.Read(_folders.InHome("missing"))));
        }

        [UnixTestMethod]
        public void Read_LinkThatLeadsToItself_SaysItCannotBeRead()
        {
            string link = Path.Combine(_folders.Root, "circle");
            Directory.CreateSymbolicLink(link, "circle");

            StringAssert.StartsWith(ReasonOf(_loader.Read(link)), "Its plugin.json could not be read: ");
        }

        [UnixTestMethod]
        public void Find_LinksToFolders_AreResolvedAllTheWay()
        {
            // The plugins folder behind one link, the plugin another, and a version folder that is itself reached through a link.
            string real = _folders.InHome("versions/2/images");
            PluginFolders.Write(real, "plugin.json", PluginFolders.Manifest("images"));
            Directory.CreateSymbolicLink(_folders.InHome("current"), "versions/2");
            Directory.CreateSymbolicLink(Path.Combine(_folders.Root, "one"), "../current/images");
            Directory.CreateSymbolicLink(Path.Combine(_folders.Root, "two"), real);
            Directory.CreateSymbolicLink(_folders.InHome("extensions"), "plugins");
            PluginFolders.Write(_folders.Root, "a-file", "no folder");

            PluginCandidate<string> found = _loader.Find(_folders.InHome("extensions") + "/").Single();

            Assert.AreEqual(("images", "1.2.3", real), (found.Id, found.Version, found.Folder));
        }

        [UnixTestMethod]
        public void Find_LinkThatLeadsNowhere_IsFoundWithTheReason()
        {
            string link = Path.Combine(_folders.Root, "dangling");
            Directory.CreateSymbolicLink(link, "missing");

            PluginCandidate<string> found = _loader.Find(_folders.Root).Single();

            Assert.AreEqual((link, "There is no such folder."), (found.Folder, ReasonOf(found)));
        }

        [TestMethod]
        public void Find_PluginsFolderThatCannotBeRead_Throws()
        {
            PluginsFolderException exception = Assert.ThrowsException<PluginsFolderException>(() => _loader.Find(_folders.InHome("missing")));

            StringAssert.StartsWith(exception.Message, $"SAMPLE_PLUGINS, {_folders.InHome("missing")}, could not be read: ");
        }

        public void Dispose()
        {
            _folders.Dispose();
        }

        private static string ReasonOf(PluginCandidate<string> candidate)
        {
            Assert.IsInstanceOfType<UnreadablePlugin<string>>(candidate);
            return ((UnreadablePlugin<string>)candidate).Skipped.Reason;
        }
    }
}
