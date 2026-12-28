using Microsoft.Extensions.DependencyInjection;

namespace EasyReasy.Plugins
{
    /// <summary>
    /// <c>--check-plugin &lt;folder&gt;</c>: whether the host would load the plugin in a folder, for an updater to ask before it
    /// switches versions. It loads the plugin as the host does, among the host's own registrations, which are thrown away, and
    /// starts and prepares nothing. Its arguments and exit codes are a contract with whoever runs it.
    /// </summary>
    public static class PluginCheckCommand
    {
        /// <summary>The argument that asks for the check, followed by the plugin's folder.</summary>
        public const string Flag = "--check-plugin";

        /// <summary>Exit code: the host would load the plugin, as far as the check can tell.</summary>
        public const int Loads = 0;

        /// <summary>Exit code: the host would skip the plugin. The reason is written to the errors.</summary>
        public const int Refused = 1;

        /// <summary>Exit code: the arguments are wrong, and no plugin was looked at.</summary>
        public const int Usage = 2;

        /// <summary>Runs the check <paramref name="args"/> ask for, writing one line about it, and answers the exit code.</summary>
        /// <param name="args">All the program's arguments.</param>
        /// <param name="loader">The host's loader.</param>
        /// <param name="hostServices">Makes the host's own registrations, as they are before plugins are loaded. Not called when the arguments are wrong.</param>
        /// <param name="output">Told that the plugin loads.</param>
        /// <param name="errors">Told why it does not, or what the arguments are.</param>
        public static int Run<TPlugin, TSection, TRegistrations>(
            IReadOnlyList<string> args,
            PluginLoader<TPlugin, TSection, TRegistrations> loader,
            Func<IMvcBuilder> hostServices,
            TextWriter output,
            TextWriter errors)
            where TPlugin : class
            where TSection : notnull
            where TRegistrations : class
        {
            if (args is not [Flag, string folder] || string.IsNullOrWhiteSpace(folder) || folder.StartsWith("--", StringComparison.Ordinal))
            {
                errors.WriteLine($"Usage: {AppDomain.CurrentDomain.FriendlyName} {Flag} <the plugin's folder>");
                return Usage;
            }

            IMvcBuilder mvc = hostServices();
            try
            {
                PluginManifest<TSection> manifest = loader.Check(folder, mvc).Manifest;
                output.WriteLine($"This server loads the plugin {manifest.Id} {manifest.Version}.");
                return Loads;
            }
            catch (PluginRefusedException refusal)
            {
                errors.WriteLine(refusal.Message);
                return Refused;
            }
        }
    }
}
