using EasyReasy.Commands.Kiota.Tests.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace EasyReasy.Commands.Kiota.Tests
{
    [TestClass]
    public class ModelExtensionsTests
    {
        private static readonly Order Order = new Order { Status = OrderStatus.Sent, Notes = "Kök", IsPaid = false };

        [TestMethod]
        public void ToResult_Model_IsSpelledAsTheApiSpellsIt()
        {
            Assert.AreEqual("""{"status":"sent","notes":"Kök","is_paid":false}""", Order.ToResult().Json);
        }

        [TestMethod]
        public void ToResult_Models_IsAnArray()
        {
            Assert.AreEqual("""[{"status":"sent","notes":"Kök","is_paid":false},{"year":1}]""", new List<Order> { Order, new Order { Year = 1 } }.ToResult().Json);
            Assert.AreEqual("[]", new List<Order>().ToResult().Json);
        }

        [TestMethod]
        public void ToJsonNode_NoModel_IsNull()
        {
            Assert.IsNull(((Order?)null).ToJsonNode());
            Assert.AreEqual("sent", Order.ToJsonNode()?["status"]?.GetValue<string>());
        }
    }
}
