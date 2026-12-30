using EasyReasy.Commands.Kiota.Tests.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace EasyReasy.Commands.Kiota.Tests
{
    [TestClass]
    public class ApiAnswerTests
    {
        [TestMethod]
        public void Required_NothingAnswered_IsNotForARemoteCaller()
        {
            CommandException exception = Assert.ThrowsException<CommandException>(() => ApiAnswer.Required<Order>(null));

            Assert.AreEqual("The server answered without the content the API promises.", exception.Message);
            Assert.IsFalse(exception.IsForRemoteCaller);
        }

        [TestMethod]
        public void Required_ContentAnswered_IsReturned()
        {
            Order order = new Order();

            Assert.AreSame(order, ApiAnswer.Required(order));
        }
    }
}
