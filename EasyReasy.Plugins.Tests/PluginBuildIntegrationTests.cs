using System.Collections.Concurrent;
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
        /// <summary>For the build and for reading what it writes together.</summary>
        private static readonly TimeSpan BuildLimit = TimeSpan.FromMinutes(2);

        /// <summary>For a killed build to be gone and the last of its output to be read.</summary>
        private static readonly TimeSpan KillLimit = TimeSpan.FromSeconds(10);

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
            ConcurrentQueue<string> output = new ConcurrentQueue<string>();
            build.OutputDataReceived += (_, line) => output.Enqueue(line.Data ?? "");
            build.ErrorDataReceived += (_, line) => output.Enqueue(line.Data ?? "");
            build.BeginOutputReadLine();
            build.BeginErrorReadLine();

            if (!await EndsWithinAsync(build, BuildLimit))
            {
                // Every process of the build runs as this test's user, so the kill is not refused. One that node left behind by exiting
                // first is not looked for: it no longer belongs to node's tree.
                build.Kill(entireProcessTree: true);
                string leftover = await EndsWithinAsync(build, KillLimit) ? "" : " Something it started still runs and holds its output open.";
                Assert.Fail($"The build did not finish within {BuildLimit}.{leftover} It wrote:{Environment.NewLine}{string.Join(Environment.NewLine, output)}");
            }

            Assert.AreEqual(0, build.ExitCode, string.Join(Environment.NewLine, output));
        }

        /// <summary>Whether the process exits and its output closes within the limit. A process it started can keep the output open after it.</summary>
        private static async Task<bool> EndsWithinAsync(Process process, TimeSpan limit)
        {
            using CancellationTokenSource timeout = new CancellationTokenSource(limit);
            try
            {
                await process.WaitForExitAsync(timeout.Token);
                return true;
            }
            catch (OperationCanceledException)
            {
                return false;
            }
        }
    }
}
