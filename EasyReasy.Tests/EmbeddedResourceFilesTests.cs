using DefaultRoot;
using System.Reflection;

namespace EasyReasy.Tests
{
    [TestClass]
    public class EmbeddedResourceFilesTests
    {
        private static Assembly DefaultFixture => typeof(DefaultRootResources).Assembly;

        [TestMethod]
        public void OpenRead_WithFileUnderRootNamespace_ReturnsItsContent()
        {
            // Arrange: the fixture's assembly name differs from its root namespace, which names the file, so a lookup under the assembly name misses it
            using Stream stream = EmbeddedResourceFiles.OpenRead(DefaultFixture, "Texts/default.txt");
            using StreamReader reader = new StreamReader(stream);

            // Act
            string content = reader.ReadToEnd();

            // Assert
            Assert.AreEqual("embedded under the root namespace", content.Trim());
        }

        [TestMethod]
        public void OpenRead_WithMissingFile_ThrowsFileNotFoundException()
        {
            // Act & Assert
            FileNotFoundException exception = Assert.ThrowsException<FileNotFoundException>(() => EmbeddedResourceFiles.OpenRead(DefaultFixture, "Texts/missing.txt"));
            Assert.AreEqual("Texts/missing.txt", exception.FileName);
        }

        [TestMethod]
        public void OpenRead_WithFolderPath_ThrowsFileNotFoundException()
        {
            // Act & Assert
            Assert.ThrowsException<FileNotFoundException>(() => EmbeddedResourceFiles.OpenRead(DefaultFixture, "Texts"));
        }

        [TestMethod]
        public void OpenRead_WithNullAssembly_ThrowsArgumentNullException()
        {
            // Act & Assert
            Assert.ThrowsException<ArgumentNullException>(() => EmbeddedResourceFiles.OpenRead(null!, "Texts/default.txt"));
        }

        [TestMethod]
        public void OpenRead_WithNullPath_ThrowsArgumentNullException()
        {
            // Act & Assert
            Assert.ThrowsException<ArgumentNullException>(() => EmbeddedResourceFiles.OpenRead(DefaultFixture, null!));
        }
    }
}
