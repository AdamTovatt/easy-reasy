using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace EasyReasy.Commands.Tests
{
    [TestClass]
    public class CommandNamingTests
    {
        private static readonly CommandDefinition<string>[] Commands = { ThingCommand.Definition };

        private readonly CommandLineNaming _commandLine = new CommandLineNaming("app", Commands);
        private readonly ToolNaming _tool = new ToolNaming(Commands);

        [TestMethod]
        public void Call_NoArguments_IsTheCommandAlone()
        {
            Assert.AreEqual("'app things change'", _commandLine.Call("things change"));
            Assert.AreEqual("things_change", _tool.Call("things change"));
        }

        [TestMethod]
        public void Call_EachKindOfArgument_ReadsAsEachHostTakesIt()
        {
            CallArgument[] arguments =
            {
                new CallArgument("thingId", "x"),
                new CallArgument("otherId", "o1"),
                new CallArgument("otherId", "o2"),
                new CallArgument("--name", "Kök"),
                new CallArgument("--archived"),
            };

            Assert.AreEqual("'app things change x o1 o2 --name Kök --archived'", _commandLine.Call("things change", arguments));
            Assert.AreEqual("""things_change {"thingId":"x","otherId":["o1","o2"],"name":"Kök","archived":true}""", _tool.Call("things change", arguments));
        }

        [TestMethod]
        public void Call_BodyInAToolCall_IsTheObject()
        {
            Assert.AreEqual("""things_change {"body":{"a":1}}""", _tool.Call("things change", new CallArgument("--body", """{"a":1}""")));
        }

        [TestMethod]
        public void Call_NobodyCanMake_IsAMistakeInTheMessage()
        {
            foreach (ICommandNaming naming in new ICommandNaming[] { _commandLine, _tool })
            {
                Assert.ThrowsException<InvalidOperationException>(() => naming.Call("things destroy"));
                Assert.ThrowsException<InvalidOperationException>(() => naming.Call("things change", new CallArgument("--nope", "x")));
                Assert.ThrowsException<InvalidOperationException>(() => naming.Call("things change", new CallArgument("--name")));
                Assert.ThrowsException<InvalidOperationException>(() => naming.Call("things change", new CallArgument("--archived", "true")));
            }
        }
    }
}
