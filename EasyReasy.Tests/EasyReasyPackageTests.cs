using System.IO.Compression;
using System.Reflection;

namespace EasyReasy.Tests
{
    /// <summary>
    /// Checks the package EasyReasy packs on build, since the fixtures import its build targets by path, not from the package.
    /// </summary>
    [TestClass]
    public class EasyReasyPackageTests
    {
        [TestMethod]
        public void Package_WhenPacked_CarriesBuildTransitiveTargets()
        {
            // Arrange
            string projectDirectory = GetEasyReasyProjectDirectory();
            string packagePath = GetPackagePath(projectDirectory);
            string expectedTargets = File.ReadAllText(Path.Combine(projectDirectory, "buildTransitive", "EasyReasy.targets"));

            // Act
            using ZipArchive package = ZipFile.OpenRead(packagePath);
            ZipArchiveEntry? targetsEntry = package.GetEntry("buildTransitive/EasyReasy.targets");

            // Assert
            Assert.IsNotNull(targetsEntry, $"{packagePath} has no buildTransitive/EasyReasy.targets.");
            using StreamReader reader = new StreamReader(targetsEntry.Open());
            Assert.AreEqual(expectedTargets, reader.ReadToEnd());
        }

        private static string GetEasyReasyProjectDirectory()
        {
            AssemblyMetadataAttribute? metadata = typeof(EasyReasyPackageTests).Assembly
                .GetCustomAttributes<AssemblyMetadataAttribute>()
                .SingleOrDefault(attribute => attribute.Key == "EasyReasyProjectDirectory");

            return metadata?.Value ?? throw new InvalidOperationException("The test assembly does not name EasyReasy's project directory.");
        }

        private static string GetPackagePath(string projectDirectory)
        {
            Assembly testAssembly = typeof(EasyReasyPackageTests).Assembly;
            string configuration = testAssembly.GetCustomAttribute<AssemblyConfigurationAttribute>()?.Configuration
                ?? throw new InvalidOperationException("The test assembly does not name its build configuration.");

            string informationalVersion = typeof(EmbeddedResourceProvider).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                ?? throw new InvalidOperationException("EasyReasy does not name its version.");
            string version = informationalVersion.Split('+')[0];

            return Path.Combine(projectDirectory, "bin", configuration, $"EasyReasy.{version}.nupkg");
        }
    }
}
