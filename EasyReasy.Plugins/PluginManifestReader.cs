using System.Text.Json;

namespace EasyReasy.Plugins
{
    /// <summary>Reads what a folder's <c>plugin.json</c> says, loading nothing.</summary>
    internal sealed class PluginManifestReader<TSection>
        where TSection : notnull
    {
        private const string FileName = "plugin.json";

        private readonly int _api;
        private readonly Func<JsonElement, PluginIdentity, TSection> _readSection;

        public PluginManifestReader(int api, Func<JsonElement, PluginIdentity, TSection> readSection)
        {
            _api = api;
            _readSection = readSection;
        }

        public PluginCandidate<TSection> Read(string path)
        {
            string folder = Path.GetFullPath(path);
            try
            {
                folder = FolderPaths.Resolve(folder);
                using FileStream file = File.OpenRead(Path.Combine(folder, FileName));
                using JsonDocument document = JsonDocument.Parse(file);
                return Read(folder, document.RootElement);
            }
            catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
            {
                return Unreadable(folder, Directory.Exists(folder) ? $"It has no {FileName}." : "There is no such folder.");
            }
            catch (Exception exception)
            {
                // Whatever else a file can do wrong, such as text that is no text (a lone \ud800), is the plugin's.
                return Unreadable(folder, CouldNotBeRead(exception));
            }
        }

        private PluginCandidate<TSection> Read(string folder, JsonElement json)
        {
            if (json.ValueKind != JsonValueKind.Object)
            {
                return Unreadable(folder, $"Its {FileName} is not a JSON object.");
            }

            string? id = Text(json, "id") is { } given && IsId(given) ? given : null;
            string? name = Text(json, "name");
            string? version = Text(json, "version");
            UnreadablePlugin<TSection> Refused(string reason) => new UnreadablePlugin<TSection>(new SkippedPlugin { Folder = folder, Id = id, Name = name, Version = version, Reason = reason });

            // The id first, which says which plugin the rest is about, then the api: in a plugin for another one, nothing
            // else need mean what it means here.
            if (id == null)
            {
                return Refused("Its id must be lowercase letters, digits and hyphens.");
            }

            if (!json.TryGetProperty("api", out JsonElement api) || api.ValueKind != JsonValueKind.Number || !api.TryGetInt32(out int number))
            {
                return Refused("Its api must be a whole number.");
            }

            if (number != _api)
            {
                return Refused($"It is for plugin api {number}, and this server's is {_api}.");
            }

            if (name == null)
            {
                return Refused("It has no name.");
            }

            if (version == null)
            {
                return Refused("It has no version.");
            }

            PluginIdentity identity = new PluginIdentity(id, name, version, folder);
            string? assembly = null;
            if (json.TryGetProperty("serverAssembly", out _))
            {
                if (Text(json, "serverAssembly") is not { } relative)
                {
                    return Refused("Its serverAssembly must be the path of an assembly in the plugin's folder.");
                }

                assembly = Path.GetFullPath(relative, folder);
                if (!FolderPaths.IsInside(assembly, folder))
                {
                    return Refused($"Its server assembly {relative} is outside the plugin's folder.");
                }

                if (!File.Exists(assembly))
                {
                    return Refused($"Its server assembly {relative} is not there.");
                }
            }

            try
            {
                return new ReadablePlugin<TSection>(new PluginManifest<TSection>(identity, assembly, _readSection(json, identity)));
            }
            catch (PluginRefusedException refusal)
            {
                return Refused(refusal.Message);
            }
            catch (Exception exception)
            {
                // Here rather than where the file is read, so that the plugin is still known by its id.
                return Refused(CouldNotBeRead(exception));
            }
        }

        private static string CouldNotBeRead(Exception exception)
        {
            return $"Its {FileName} could not be read: {exception.Message}";
        }

        private static bool IsId(string text)
        {
            return text.All(character => character is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-');
        }

        private static UnreadablePlugin<TSection> Unreadable(string folder, string reason)
        {
            return new UnreadablePlugin<TSection>(new SkippedPlugin { Folder = folder, Id = null, Name = null, Version = null, Reason = reason });
        }

        /// <summary>The text under <paramref name="property"/>; null when there is none, or it is blank or not text.</summary>
        private static string? Text(JsonElement json, string property)
        {
            return json.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
                ? value.GetString()
                : null;
        }
    }
}
