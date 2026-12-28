using System.IO.Compression;
using System.Reflection;

namespace EasyReasy.Plugins.Tests
{
    /// <summary>The list of the framework's assemblies, and that the package carries what embeds it.</summary>
    [TestClass]
    public sealed class FrameworkAssembliesTests
    {
        [TestMethod]
        public void OfTheProjectOf_ProjectWithTheTargets_AreTheFrameworksAndNoPackages()
        {
            IReadOnlyList<string> names = FrameworkAssemblies.OfTheProjectOf(typeof(FrameworkAssembliesTests));

            CollectionAssert.IsSubsetOf(new[] { "System.Runtime", "System.Data.Common", "Microsoft.AspNetCore.Mvc.Core", "Microsoft.Extensions.DependencyInjection.Abstractions" }, names.ToList());
            CollectionAssert.DoesNotContain(names.ToList(), "Microsoft.AspNetCore.TestHost");
            CollectionAssert.DoesNotContain(names.ToList(), "EasyReasy.Plugins");
        }

        [TestMethod]
        public void OfTheProjectOf_ProjectWithoutTheTargets_SaysWhatIsMissing()
        {
            InvalidOperationException exception = Assert.ThrowsException<InvalidOperationException>(() => FrameworkAssemblies.OfTheProjectOf(typeof(EnvironmentVariables.VariableName)));

            StringAssert.Contains(exception.Message, "The project that holds the host's class VariableName, EasyReasy.EnvironmentVariables, must reference the EasyReasy.Plugins package itself");
        }

        /// <summary>The tests import the targets by path, not from the package.</summary>
        [TestMethod]
        public void Package_WhenPacked_CarriesTheTargets()
        {
            Dictionary<string, string?> project = typeof(FrameworkAssembliesTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().ToDictionary(data => data.Key, data => data.Value);
            string directory = project["EasyReasyPluginsDirectory"]!;
            string version = typeof(FrameworkAssemblies).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];

            using ZipArchive package = ZipFile.OpenRead(Path.Combine(directory, "bin", project["Configuration"]!, $"EasyReasy.Plugins.{version}.nupkg"));
            using StreamReader targets = new StreamReader(package.GetEntry("build/EasyReasy.Plugins.targets")!.Open());

            Assert.AreEqual(File.ReadAllText(Path.Combine(directory, "build", "EasyReasy.Plugins.targets")), targets.ReadToEnd());
        }
    }
}
