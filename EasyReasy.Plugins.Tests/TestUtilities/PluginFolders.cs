namespace EasyReasy.Plugins.Tests.TestUtilities
{
    /// <summary>A folder of plugins of a test's own, deleted on dispose.</summary>
    public sealed class PluginFolders : IDisposable
    {
        public const string SampleAssembly = "SamplePlugin.dll";

        private readonly string _home = Directory.CreateTempSubdirectory("easyreasy-plugins-").FullName;

        public PluginFolders()
        {
            // Loaded plugins are named by where they really are, which a temporary folder behind a link is not.
            _home = FolderPaths.Resolve(_home);
            Root = InHome("plugins");
            Directory.CreateDirectory(Root);
        }

        /// <summary>The folder whose folders are the plugins.</summary>
        public string Root { get; }

        public static string Manifest(string id, string? serverAssembly = null, int api = 2)
        {
            string assembly = serverAssembly == null ? string.Empty : $", \"serverAssembly\": \"{serverAssembly}\"";
            return $$"""{ "id": "{{id}}", "name": "Test {{id}}", "version": "1.2.3", "api": {{api}}{{assembly}} }""";
        }

        /// <summary>A path beside <see cref="Root"/>, where no plugin is looked for.</summary>
        public string InHome(string name)
        {
            return Path.Combine(_home, name);
        }

        /// <summary>Makes a plugin folder holding <paramref name="manifest"/>, or no <c>plugin.json</c> when it is null, and answers its path.</summary>
        public string Add(string folderName, string? manifest)
        {
            string folder = Path.Combine(Root, folderName);
            Directory.CreateDirectory(folder);
            if (manifest != null)
            {
                Write(folder, "plugin.json", manifest);
            }

            return folder;
        }

        /// <summary>Makes a plugin with the SamplePlugin fixture as its server assembly, and answers its folder.</summary>
        public string AddSample(string id)
        {
            string folder = Add(id, Manifest(id, SampleAssembly));
            foreach (string file in Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "sample-plugin")))
            {
                File.Copy(file, Path.Combine(folder, Path.GetFileName(file)));
            }

            return folder;
        }

        /// <summary>Makes a plugin whose server assembly a test writes, and answers its folder.</summary>
        public string AddEmitted(Action<EmittedPlugin> add)
        {
            string folder = Add("emitted", Manifest("emitted", "Emitted.dll"));
            EmittedPlugin.Write(Path.Combine(folder, "Emitted.dll"), add);
            return folder;
        }

        /// <summary>Makes a plugin whose one controller has an action on the route <paramref name="template"/>, and answers its folder.</summary>
        public string AddWithController(string template)
        {
            return AddEmitted(assembly =>
            {
                assembly.AddEntry("Entry");
                assembly.AddController(template);
            });
        }

        public static void Write(string folder, string relativePath, string contents)
        {
            string path = Path.Combine(folder, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, contents);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_home, recursive: true);
            }
            catch (UnauthorizedAccessException)
            {
                // Windows keeps an assembly that was loaded.
            }
        }
    }
}
