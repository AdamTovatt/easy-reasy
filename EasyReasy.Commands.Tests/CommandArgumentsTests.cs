using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace EasyReasy.Commands.Tests
{
    [TestClass]
    public class CommandArgumentsTests
    {
        [TestMethod]
        public void Bind_ValueThatDoesNotFit_NamesTheArgumentAsEachHostDoes()
        {
            FlagDefinition<Guid?> flag = Flag.Optional("--room", "roomId", ArgumentTypes.Id);
            CommandDefinition<string> command = Binding.Taking(flag);

            CommandException onCommandLine = Assert.ThrowsException<CommandException>(
                () => Binding.FromCommandLine(command, "--room", "x"));
            CommandException inToolCall = Assert.ThrowsException<CommandException>(
                () => Binding.FromToolCall(command, """{"room":"x"}"""));

            Assert.AreEqual("--room takes an id (a GUID), not 'x'. Usage: app test [--room <roomId>]", onCommandLine.Message);
            Assert.AreEqual("room takes an id (a GUID), not 'x'. Usage: test([room: <roomId>])", inToolCall.Message);
        }

        [TestMethod]
        public void Bind_ValuesTheCommandNeverReads_AreRefusedInTheDefinitionsOrder()
        {
            CommandDefinition<string> command = Binding.Taking(
                Flag.Optional("--first", "number", ArgumentTypes.WholeNumber), Flag.Optional("--second", "number", ArgumentTypes.WholeNumber));

            CommandException both = Assert.ThrowsException<CommandException>(
                () => Binding.FromCommandLine(command, "--second", "b", "--first", "a"));
            CommandException second = Assert.ThrowsException<CommandException>(
                () => Binding.FromToolCall(command, """{"second":"b","first":"1"}"""));

            StringAssert.StartsWith(both.Message, "--first takes a whole number, not 'a'.");
            StringAssert.StartsWith(second.Message, "second takes a whole number, not 'b'.");
        }

        [TestMethod]
        public void Get_ArgumentTheDefinitionDoesNotList_IsAMistakeInTheCommand()
        {
            // The same name is not enough: the argument read has to be the one declared, with its type.
            CommandArguments arguments = Binding.FromCommandLine(Binding.Taking(Flag.Optional("--name", "text")), "--name", "x");

            InvalidOperationException exception = Assert.ThrowsException<InvalidOperationException>(
                () => arguments.Get(Flag.Optional("--name", "text")));

            StringAssert.Contains(exception.Message, "'test' reads the argument '--name', which its definition does not list");
        }

        [TestMethod]
        public void Get_LocalPath_IsThePathAsGiven()
        {
            PositionalDefinition<LocalPath> input = Positional.LocalPath("path");
            FlagDefinition<LocalPath> output = Flag.RequiredLocalPath("--output", "path");

            CommandArguments arguments = Binding.FromCommandLine(Binding.Taking(input, output), "in.pdf", "--output", "out.pdf");

            Assert.AreEqual("in.pdf", arguments.Get(input).Value);
            Assert.AreEqual("out.pdf", arguments.Get(output).Value);
        }

        [TestMethod]
        public void Refuse_RuleOfTheCommandsOwn_EndsInTheUsage()
        {
            CommandArguments arguments = Binding.FromToolCall(Binding.Taking(ThingCommand.Name), "{}");

            Assert.AreEqual("Not both. Usage: test([name: <text>])", arguments.Refuse("Not both.").Message);
        }

        [TestMethod]
        public void Bind_SomeFlagRequiredAndNoneGiven_IsRefused()
        {
            CommandDefinition<string> command = RequiringSomeFlag();

            CommandException exception = Assert.ThrowsException<CommandException>(() => Binding.FromCommandLine(command));

            StringAssert.StartsWith(exception.Message, "Give at least one field to set. Usage: ");
        }

        [TestMethod]
        public void Bind_SomeFlagRequiredAndASwitchGiven_IsEnough()
        {
            Assert.IsTrue(Binding.FromCommandLine(RequiringSomeFlag(), "--archived").Get(ThingCommand.Archived));
        }

        private static CommandDefinition<string> RequiringSomeFlag()
        {
            return new CommandDefinition<string>
            {
                Command = "test",
                Summary = "A test command.",
                Offer = CommandOffer.CommandLineAndTool,
                Effect = CommandEffect.Changes,
                Flags = new FlagDefinition[] { ThingCommand.Name, ThingCommand.Archived },
                RequiresSomeFlag = true,
                Create = (arguments, _) => new BuiltCommand(arguments),
            };
        }
    }
}
