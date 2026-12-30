using EasyReasy.Commands.Kiota.Tests.Models;
using Microsoft.Kiota.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace EasyReasy.Commands.Kiota.Tests
{
    /// <summary>
    /// A body is carried whole or refused, naming the field the model would have dropped.
    /// </summary>
    /// <remarks>
    /// Whole messages are compared, the order of the fields in them included: they are what the caller reads, and the order is
    /// the model's own.
    /// </remarks>
    [TestClass]
    public class RequestBodyTests
    {
        [TestMethod]
        public void ReadAs_BodyTheModelCarries_IsReadAndKeptAsWritten()
        {
            string json = """
                {
                  "customerId": "11111111-1111-1111-1111-111111111111", "due": "2026-09-30", "status": "sent", "year": 2026,
                  "notes": null, "is_paid": true, "tags": ["a", "b"], "labels": { "any": { "thing": 1 } }, "extra": [1, { "b": null }],
                  "reminder": "P3D", "signature": "aGk=",
                  "lines": [ { "description": "A", "unitPrice": 12.50 }, null, { "description": "B", "unitPrice": null } ]
                }
                """;

            JsonBody<Order> body = Read(json);

            Assert.AreEqual(json, body.Json);
            Assert.AreEqual(new Date(2026, 9, 30), body.Model.Due);
            Assert.AreEqual(OrderStatus.Sent, body.Model.Status);
            Assert.AreEqual(true, body.Model.IsPaid);
            CollectionAssert.AreEqual("hi"u8.ToArray(), body.Model.Signature);
            Assert.AreEqual(3, body.Model.Lines?.Count);
            Assert.AreEqual(12.5, body.Model.Lines?[0].UnitPrice);
        }

        [TestMethod]
        [DataRow("""{ "Notes": "x" }""", "The body's Notes is not a field of Order; its fields are customerId, due, status, year, notes, is_paid, lines, tags, labels, extra, reminder, signature.", DisplayName = "misspelt")]
        [DataRow("""{ "lines": [ { "unitPrice": 1 }, { "unitprice": 2 } ] }""", "The body's lines[1].unitprice is not a field of OrderLine; its fields are description, unitPrice.", DisplayName = "misspelt in an entry")]
        [DataRow("""{ "lines": [ { "unitPrice": "1.00" } ] }""", "The body's lines[0].unitPrice could not be read as OrderLine's unitPrice: the value has the wrong type, or is not one it accepts.", DisplayName = "number as a string")]
        [DataRow("""{ "is_paid": "yes" }""", "The body's is_paid could not be read as Order's is_paid: the value has the wrong type, or is not one it accepts.", DisplayName = "renamed field")]
        [DataRow("""{ "status": "paid" }""", "The body's status could not be read as Order's status: the value has the wrong type, or is not one it accepts.", DisplayName = "enum")]
        [DataRow("""{ "due": "30/09/2026" }""", "The body's due could not be read as Order's due: the value has the wrong type, or is not one it accepts.", DisplayName = "date")]
        [DataRow("""{ "customerId": "x" }""", "The body's customerId could not be read as Order's customerId: the value has the wrong type, or is not one it accepts.", DisplayName = "id")]
        [DataRow("""{ "lines": { "unitPrice": 1 } }""", "The body's lines should be a list.", DisplayName = "object for a list")]
        [DataRow("""{ "lines": [ 1 ] }""", "The body's lines[0] should be an object (OrderLine).", DisplayName = "number for an object")]
        [DataRow("""{ "tags": [ "a", 1 ] }""", "The body's tags[1] could not be read: the value has the wrong type.", DisplayName = "number for a string entry")]
        [DataRow("[]", "The body's top level should be an object (Order).", DisplayName = "list at the top")]
        public void ReadAs_WhatTheModelWouldDrop_IsRefusedByItsPath(string json, string expected)
        {
            Assert.AreEqual(expected, Assert.ThrowsException<CommandException>(() => Read(json)).Message);
        }

        [TestMethod]
        [DataRow("{ year: 1 ", "The body is not valid JSON: ")]
        [DataRow("""{ "year": 99999999999 }""", "The body does not fit Order: ")]
        [DataRow("""{ "reminder": "P20000000D" }""", "The body does not fit Order: ")]
        public void ReadAs_WhatCannotBeReadAtAll_SaysWhy(string json, string expected)
        {
            StringAssert.StartsWith(Assert.ThrowsException<CommandException>(() => Read(json)).Message, expected);
        }

        [TestMethod]
        public void ReadAs_BodyFromAFile_IsNamedAsTheFile()
        {
            RequestBody misspelt = new RequestBody("""{ "Notes": "x" }""", RequestBodyOrigin.File("order.json"));
            RequestBody broken = new RequestBody("{", RequestBodyOrigin.File("order.json"));

            StringAssert.StartsWith(
                Assert.ThrowsException<CommandException>(() => misspelt.ReadAs(Order.CreateFromDiscriminatorValue)).Message, "The body file's Notes is not");
            StringAssert.StartsWith(
                Assert.ThrowsException<CommandException>(() => broken.ReadAs(Order.CreateFromDiscriminatorValue)).Message, "order.json is not valid JSON");
        }

        [TestMethod]
        public void EveryField_ModelWithUnsetFields_WritesThemAsNull()
        {
            JsonBody<OrderLine> body = JsonBody<OrderLine>.EveryField(new OrderLine { UnitPrice = 1.5 });

            Assert.AreEqual("""{"unitPrice":1.5,"description":null}""", body.Json);
        }

        private static JsonBody<Order> Read(string json)
        {
            return new RequestBody(json, RequestBodyOrigin.Inline).ReadAs(Order.CreateFromDiscriminatorValue);
        }
    }
}
