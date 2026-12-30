using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace EasyReasy.Commands.Tests
{
    [TestClass]
    public class ErrorLineTests
    {
        [TestMethod]
        public void For_EachKindOfFailure_SaysWhichItIs()
        {
            Assert.AreEqual("Error: Not logged in.", ErrorLine.For(new CommandException("Not logged in.")));
            Assert.AreEqual("Error: could not reach the server: Name not known", ErrorLine.For(new HttpRequestException("Name not known")));
            Assert.AreEqual("Unexpected error: Something broke.", ErrorLine.For(new InvalidOperationException("Something broke.")));
        }

        [TestMethod]
        public void For_ReasonSpanningLines_IsOneLine()
        {
            Assert.AreEqual("Error: Broken: a | b | c.", ErrorLine.For(new CommandException("Broken: a\n| b |\r\n  c.")));
        }
    }
}
