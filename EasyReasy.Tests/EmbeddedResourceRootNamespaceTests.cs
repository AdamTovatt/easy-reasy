using DefaultRoot;
using Microsoft.Extensions.FileProviders;
using System.Reflection;

namespace EasyReasy.Tests
{
    /// <summary>
    /// Proves how an assembly's embedded resources are found when its name differs from its root namespace,
    /// against the fixture assemblies in EasyReasy.Tests.Fixtures, built with EasyReasy's buildTransitive targets.
    /// </summary>
    [TestClass]
    public class EmbeddedResourceRootNamespaceTests
    {
        private static Assembly DefaultFixture => typeof(DefaultRootResources).Assembly;

        [TestMethod]
        public void Constructor_WithNullRootNamespace_ThrowsArgumentNullException()
        {
            // Act & Assert
            Assert.ThrowsException<ArgumentNullException>(() => new EmbeddedResourceRootNamespaceAttribute(null!));
        }

        [TestMethod]
        public void RootNamespaceOf_WithNullAssembly_ThrowsArgumentNullException()
        {
            // Act & Assert
            Assert.ThrowsException<ArgumentNullException>(() => EmbeddedResourceNames.RootNamespaceOf(null!));
        }

        [TestMethod]
        public void RootNamespaceOf_WithGeneratedAttribute_ReturnsProjectRootNamespace()
        {
            // Act
            string rootNamespace = EmbeddedResourceNames.RootNamespaceOf(DefaultFixture);

            // Assert
            Assert.AreEqual("DefaultRoot", rootNamespace);
        }

        [TestMethod]
        public async Task ReadAsStringAsync_WithGeneratedAttribute_FindsResourceUnderRootNamespace()
        {
            // Arrange
            IResourceProvider provider = new EmbeddedResourceProvider(DefaultFixture);

            // Act
            string content = await provider.ReadAsStringAsync(DefaultRootResources.DefaultText);

            // Assert
            Assert.AreEqual("embedded under the root namespace", content.Trim());
        }

        [TestMethod]
        public async Task CreateInstanceAsync_WithGeneratedAttribute_FindsAndReadsCollectionResource()
        {
            // Arrange & Act: the startup check fails on a resource its provider cannot find
            ResourceManager resourceManager = await ResourceManager.CreateInstanceAsync(DefaultFixture);
            string content = await resourceManager.ReadAsStringAsync(DefaultRootResources.DefaultText);

            // Assert
            Assert.AreEqual("embedded under the root namespace", content.Trim());
        }

        [TestMethod]
        public void GetFileInfo_UnderAssemblyName_MissesResourceNamedUnderRootNamespace()
        {
            // Arrange: the lookup EasyReasy 1.x made, under the assembly's name
            EmbeddedFileProvider assemblyNameProvider = new EmbeddedFileProvider(DefaultFixture);

            // Act
            IFileInfo fileInfo = assemblyNameProvider.GetFileInfo("Texts/default.txt");

            // Assert
            Assert.IsFalse(fileInfo.Exists);
        }

        [TestMethod]
        public void RootNamespaceOf_WithHandWrittenAttribute_ReturnsItsValue()
        {
            // Arrange
            Assembly fixture = LoadFixture("RootNamespaceOverride");

            // Act
            string rootNamespace = EmbeddedResourceNames.RootNamespaceOf(fixture);

            // Assert
            Assert.AreEqual("HandWrittenRoot", rootNamespace);
        }

        [TestMethod]
        public async Task ReadAsStringAsync_WithHandWrittenAttribute_FindsResourceUnderItsValue()
        {
            // Arrange
            IResourceProvider provider = new EmbeddedResourceProvider(LoadFixture("RootNamespaceOverride"));

            // Act
            string content = await provider.ReadAsStringAsync(new Resource("Texts/override.txt"));

            // Assert
            Assert.AreEqual("embedded under the hand-written root", content.Trim());
        }

        [TestMethod]
        public void RootNamespaceOf_WithGenerationTurnedOff_ReturnsAssemblyName()
        {
            // Arrange
            Assembly fixture = LoadFixture("RootNamespaceOptOut");

            // Act
            string rootNamespace = EmbeddedResourceNames.RootNamespaceOf(fixture);

            // Assert
            Assert.AreEqual("EasyReasy.Tests.Fixtures.RootNamespaceOptOut", rootNamespace);
        }

        [TestMethod]
        public async Task ReadAsStringAsync_WithGenerationTurnedOff_FindsResourceUnderAssemblyName()
        {
            // Arrange
            IResourceProvider provider = new EmbeddedResourceProvider(LoadFixture("RootNamespaceOptOut"));

            // Act
            string content = await provider.ReadAsStringAsync(new Resource("Texts/optout.txt"));

            // Assert
            Assert.AreEqual("embedded under the assembly name", content.Trim());
        }

        [TestMethod]
        public void RootNamespaceOf_WithEmptyRootNamespace_ReturnsEmpty()
        {
            // Arrange
            Assembly fixture = LoadFixture("RootNamespaceEmpty");

            // Act
            string rootNamespace = EmbeddedResourceNames.RootNamespaceOf(fixture);

            // Assert
            Assert.AreEqual(string.Empty, rootNamespace);
        }

        [TestMethod]
        public async Task ReadAsStringAsync_WithEmptyRootNamespace_FindsResourceWithoutPrefix()
        {
            // Arrange
            IResourceProvider provider = new EmbeddedResourceProvider(LoadFixture("RootNamespaceEmpty"));

            // Act
            string content = await provider.ReadAsStringAsync(new Resource("Texts/empty.txt"));

            // Assert
            Assert.AreEqual("embedded without a prefix", content.Trim());
        }

        [TestMethod]
        public void RootNamespaceOf_WithoutCompileReferenceToEasyReasy_ReturnsAssemblyName()
        {
            // Arrange: the fixture builds only because the targets give it no attribute it cannot name
            Assembly fixture = LoadFixture("RootNamespaceWithoutCompileReference");

            // Act
            string rootNamespace = EmbeddedResourceNames.RootNamespaceOf(fixture);

            // Assert
            Assert.AreEqual("EasyReasy.Tests.Fixtures.RootNamespaceWithoutCompileReference", rootNamespace);
        }

        private static Assembly LoadFixture(string projectName)
        {
            return Assembly.Load($"EasyReasy.Tests.Fixtures.{projectName}");
        }
    }
}
