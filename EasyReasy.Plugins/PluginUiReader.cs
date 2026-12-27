using System.Security.Cryptography;
using System.Text;

namespace EasyReasy.Plugins
{
    /// <summary>Reads a plugin's <c>ui</c> folder.</summary>
    internal static class PluginUiReader
    {
        private const string FolderName = "ui";

        /// <summary>The web UI part of the plugin <paramref name="pluginId"/> in <paramref name="pluginFolder"/>; null when it has none.</summary>
        public static PluginUi? Read(string pluginId, string pluginFolder)
        {
            string folder = Path.Combine(pluginFolder, FolderName);
            return File.Exists(Path.Combine(folder, PluginUi.ModuleFileName))
                ? new PluginUi(pluginId, folder, HashOf(folder), File.Exists(Path.Combine(folder, PluginUi.StylesheetFileName)))
                : null;
        }

        /// <summary>A hash of the name and contents of every file, each hashed on its own first, so where one ends is never in doubt.</summary>
        private static string HashOf(string folder)
        {
            using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            foreach (string file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories).OrderBy(file => file, StringComparer.Ordinal))
            {
                hash.AppendData(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetRelativePath(folder, file))));
                using FileStream contents = File.OpenRead(file);
                hash.AppendData(SHA256.HashData(contents));
            }

            return Convert.ToHexStringLower(hash.GetHashAndReset())[..32];
        }
    }
}
