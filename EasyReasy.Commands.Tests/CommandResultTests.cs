using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace EasyReasy.Commands.Tests
{
    [TestClass]
    public class CommandResultTests
    {
        [TestMethod]
        public void FromNode_TextInAnyLanguage_IsWrittenAsItself()
        {
            Assert.AreEqual("""{"name":"Kök & hall"}""", CommandResult.FromNode(new JsonObject { ["name"] = "Kök & hall" }).Json);
        }

        [TestMethod]
        public void FromNode_Null_IsJsonNull()
        {
            Assert.AreEqual("null", CommandResult.FromNode(null).Json);
        }

        [TestMethod]
        public void FromValues_SomeOrNone_IsAnArrayInTheirOrder()
        {
            Assert.AreEqual("""["b","å"]""", CommandResult.FromValues(new[] { "b", "å" }).Json);
            Assert.AreEqual("[]", CommandResult.FromValues(Array.Empty<int>()).Json);
        }
    }
}
