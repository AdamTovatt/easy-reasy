using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace EasyReasy.Commands.Tests
{
    [TestClass]
    public class ToolInputTests
    {
        private const string Usage =
            "Usage: things_change(thingId, otherId..., [name: <text>], kind: <kind>, [count: <number>], [tag: <tagId>...], [archived: true], body: <JSON object>)";

        [TestMethod]
        public void Read_EveryKind_GivesEachArgumentItsValues()
        {
            CommandArguments arguments = Binding.FromToolCall(ThingCommand.Definition, $$"""
                {"archived":true,"tag":["t1","t2"],"name":"Office","kind":"k","count":3,"otherId":["o1","o2"],"thingId":"{{Binding.Id}}","body":{ "a": null } }
                """);

            Assert.AreEqual(Binding.Id, arguments.Get(ThingCommand.ThingId));
            CollectionAssert.AreEqual(new[] { "o1", "o2" }, arguments.Get(ThingCommand.OtherIds).ToArray());
            Assert.AreEqual("Office", arguments.Get(ThingCommand.Name));
            Assert.AreEqual(3, arguments.Get(ThingCommand.Count));
            CollectionAssert.AreEqual(new[] { "t1", "t2" }, arguments.Get(ThingCommand.Tags).ToArray());
            Assert.IsTrue(arguments.Get(ThingCommand.Archived));
            Assert.AreEqual("""{ "a": null }""", arguments.Get(ThingCommand.Body).Json);
            Assert.AreEqual("The body's", arguments.Get(ThingCommand.Body).Origin.Possessive);
        }

        [TestMethod]
        public void Read_NullsAndAFalseSwitch_AreLeftOut()
        {
            CommandArguments arguments = Binding.FromToolCall(
                Binding.Taking(ThingCommand.Name, ThingCommand.Archived), """{"name":null,"archived":false}""");

            Assert.IsNull(arguments.Get(ThingCommand.Name));
            Assert.IsFalse(arguments.Get(ThingCommand.Archived));
        }

        [TestMethod]
        public void Read_ScalarsWhereTextIsDeclared_AreTakenAsWritten()
        {
            CommandArguments arguments = Binding.FromToolCall(
                Binding.Taking(ThingCommand.OtherIds, ThingCommand.Name), """{"otherId":2026.50,"name":true}""");

            CollectionAssert.AreEqual(new[] { "2026.50" }, arguments.Get(ThingCommand.OtherIds).ToArray());
            Assert.AreEqual("true", arguments.Get(ThingCommand.Name));
        }

        [TestMethod]
        public void Read_ValuesThatLookLikeFlags_AreValues()
        {
            CommandArguments arguments = Binding.FromToolCall(
                Binding.Taking(ThingCommand.OtherIds, ThingCommand.Name, ThingCommand.Archived), """{"otherId":["--archived"],"name":"--name"}""");

            CollectionAssert.AreEqual(new[] { "--archived" }, arguments.Get(ThingCommand.OtherIds).ToArray());
            Assert.AreEqual("--name", arguments.Get(ThingCommand.Name));
            Assert.IsFalse(arguments.Get(ThingCommand.Archived));
        }

        [TestMethod]
        public void Read_BodyWrittenAsAString_IsItsJson()
        {
            CommandArguments arguments = Binding.FromToolCall(Binding.Taking(ThingCommand.Body), """{"body":"{\"a\":1}"}""");

            Assert.AreEqual("""{"a":1}""", arguments.Get(ThingCommand.Body).Json);
        }

        [TestMethod]
        [DataRow("""{"nope":"x"}""", "Unknown argument 'nope'.")]
        [DataRow("""{"--name":"x"}""", "Unknown argument '--name'.")]
        [DataRow("""{"name":["a","b"]}""", "name takes one value, not a list.")]
        [DataRow("""{"name":{"a":1}}""", "name takes one value, not an object.")]
        [DataRow("""{"tag":["a",null]}""", "tag takes one value, not null.")]
        [DataRow("""{"archived":"yes"}""", "archived is true or false, not a string.")]
        [DataRow("""{"body":[1]}""", "body is a JSON object, not a list.")]
        [DataRow("""{"body":{}}""", "Missing kind <kind>.")]
        [DataRow("""{"kind":"k"}""", "Missing body <JSON object>.")]
        [DataRow("""{"kind":"k","body":{},"otherId":["o"]}""", "Wrong number of arguments.")]
        [DataRow("""{"kind":"k","body":{},"thingId":"x","otherId":[]}""", "Wrong number of arguments.")]
        public void Read_CallTheCommandDoesNotTake_IsRefusedWithTheToolsUsage(string arguments, string reason)
        {
            CommandException exception = Assert.ThrowsException<CommandException>(
                () => Binding.FromToolCall(ThingCommand.Definition, arguments));

            Assert.AreEqual($"{reason} {Usage}", exception.Message);
        }
    }
}
