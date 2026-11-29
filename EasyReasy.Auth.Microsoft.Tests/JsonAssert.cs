using System.Text.Json.Nodes;

namespace EasyReasy.Auth.Microsoft.Tests
{
    /// <summary>
    /// Compares JSON by value, so a test pins every member and value without pinning the order of an object's
    /// properties, which a JSON reader ignores.
    /// </summary>
    internal static class JsonAssert
    {
        public static void AreEqual(string expected, string actual)
        {
            Assert.IsTrue(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonNode.Parse(actual)), $"Expected {expected}, got {actual}.");
        }
    }
}
