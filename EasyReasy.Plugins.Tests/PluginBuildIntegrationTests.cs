using System.Diagnostics;
using System.Reflection;
using EasyReasy.Plugins.Tests.TestUtilities;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace EasyReasy.Plugins.Tests
{
    /// <summary>
    /// What the npm package beside this one builds is a plugin folder the loader takes whole. The two agree on the names in it
    /// without sharing any code.
    /// </summary>
    [TestClass]
    public sealed class PluginBuildIntegrationTests
    {
        [TestMethod]
        public async Task Check_PluginBuiltByTheNpmPackage_LoadsItsServerPartAndWebUi()
        {
            Dictionary<string, string?> project = typeof(PluginBuildIntegrationTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().ToDictionary(data => data.Key, data => data.Value);
            RequireInstalled(project["PluginBuildDirectory"]!);
            string folder = project["WebPluginDirectory"]!;
            await BuildAsync(folder);

            LoadedPlugin<string, IReadOnlyList<string>> plugin = new SampleHost().Loader()
                .Check(Path.Combine(folder, "dist"), WebApplication.CreateBuilder().Services.AddControllers());

            Assert.AreEqual(("web-plugin", "Web plugin", "0.4.0", "blue"), (plugin.Manifest.Id, plugin.Manifest.Name, plugin.Manifest.Version, plugin.Manifest.Section));
            Assert.AreEqual("published", plugin.Registrations!.Single());
            Assert.IsNotNull(plugin.Ui);
            Assert.IsTrue(plugin.Ui.HasStylesheet);
        }

        /// <summary>Ends the test as inconclusive where <c>npm ci</c> has not been run, but in CI, where it would hide that nothing was tested.</summary>
        private static void RequireInstalled(string pluginBuildDirectory)
        {
            if (Directory.Exists(Path.Combine(pluginBuildDirectory, "node_modules")))
            {
                return;
            }

            string problem = $"Run npm ci in {pluginBuildDirectory} first.";
            if (Environment.GetEnvironmentVariable("CI") != null)
            {
                Assert.Fail(problem);
            }

            Assert.Inconclusive(problem);
        }

        private static async Task BuildAsync(string folder)
        {
            using Process build = Process.Start(new ProcessStartInfo("node", ["build.ts"])
            {
                WorkingDirectory = folder,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            })!;
            Task<string> output = build.StandardOutput.ReadToEndAsync();
            Task<string> errors = build.StandardError.ReadToEndAsync();
            await build.WaitForExitAsync();

            Assert.AreEqual(0, build.ExitCode, await output + await errors);
        }
    }
}
