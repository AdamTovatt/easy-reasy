using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace EasyReasy.Commands.Tests
{
    [TestClass]
    public class CommandCatalogTests
    {
        [TestMethod]
        public void Constructor_CommandsOfEveryOffer_ListsEachWhereItIsOffered()
        {
            CommandDefinition<string> both = Command("rooms list");
            CommandDefinition<string> commandLineOnly = Command("rooms export", CommandOffer.CommandLineOnly, Flag.RequiredLocalPath("--output", "path"));
            CommandDefinition<string> toolOnly = Command("rooms view", CommandOffer.ToolOnly);

            CommandCatalog<string> catalog = new CommandCatalog<string>(new[] { both, commandLineOnly, toolOnly });

            CollectionAssert.AreEqual(new[] { both, commandLineOnly, toolOnly }, catalog.All.ToArray());
            CollectionAssert.AreEqual(new[] { both, commandLineOnly }, catalog.CommandLine.ToArray());
            CollectionAssert.AreEqual(new[] { both, toolOnly }, catalog.Tools.ToArray());
        }

        [TestMethod]
        [DataRow(CommandOffer.CommandLineAndTool)]
        [DataRow(CommandOffer.ToolOnly)]
        public void Constructor_ToolTakingAPath_IsRefused(CommandOffer offer)
        {
            AssertRefused(
                "'rooms save' takes a path on the caller's machine (--output), so it cannot be offered as a tool.",
                Command("rooms save", offer, Flag.RequiredLocalPath("--output", "file")));
            AssertRefused(
                "'rooms load' takes a path on the caller's machine (source), so it cannot be offered as a tool.",
                Command("rooms load", offer, Positional.LocalPath("source")));
        }

        [TestMethod]
        public void Constructor_ToolTakingABody_IsNotAPath()
        {
            Assert.AreEqual(1, new CommandCatalog<string>(new[] { Command("rooms create", arguments: Flag.Body()) }).Tools.Count);
        }

        [TestMethod]
        public void Constructor_SeveralMistakes_NamesThemAll()
        {
            InvalidOperationException exception = Assert.ThrowsException<InvalidOperationException>(() => new CommandCatalog<string>(new[]
            {
                Command("rooms  list"),
                Command("rooms get", arguments: Flag.Switch("-v")),
            }));

            StringAssert.Contains(exception.Message, "'rooms  list' is not words separated by single spaces");
            StringAssert.Contains(exception.Message, "the flag '-v', which does not start with '--' and a name");
        }

        [TestMethod]
        public void Constructor_NamesThatCollide_AreRefused()
        {
            AssertRefused("'rooms list' is defined more than once.", Command("rooms list"), Command("rooms list"));
            AssertRefused("More than one command makes the tool name 'a_b_c'.", Command("a b_c"), Command("a_b c"));
            AssertRefused(
                "'rooms get' has more than one argument named 'name'.",
                Command("rooms get", arguments: new CommandArgument[] { Positional.Required("name"), Flag.Optional("--name", "text") }));
        }

        [TestMethod]
        public void Constructor_PositionalAndFlagOfOneNameOnACommandLine_IsAccepted()
        {
            new CommandCatalog<string>(new[]
            {
                Command("rooms get", CommandOffer.CommandLineOnly, Positional.Required("name"), Flag.Optional("--name", "text")),
            });
        }

        [TestMethod]
        public void Constructor_NamesAToolCannotHave_AreRefused()
        {
            AssertRefused("which is not 1 to 64 letters, digits, '_' and '-'.", Command("räume list"));
            AssertRefused("which is not 1 to 64 letters, digits, '_' and '-'.", Command($"rooms {new string('a', 60)}"));
            AssertRefused("whose property 'room.id' is not", Command("rooms get", arguments: Positional.Required("room.id")));
            AssertRefused("whose property 'roomId\n' is not", Command("rooms get", arguments: Positional.Required("roomId\n")));
        }

        [TestMethod]
        public void Constructor_RepeatedPositionalNotLast_IsRefused()
        {
            AssertRefused(
                "'rooms get' repeats 'a', which is not its last positional.",
                Command("rooms get", arguments: new CommandArgument[] { Positional.Repeatable("a", ArgumentTypes.Text), Positional.Required("b") }));
        }

        [TestMethod]
        public void Constructor_ArgumentFieldNotYetInitialized_SaysWhereToDeclareIt()
        {
            AssertRefused("declare the argument's static field above the definition", DeclaredTooEarly.Definition);
        }

        [TestMethod]
        public void Constructor_CommandHelpHides_IsRefused()
        {
            AssertRefused("'help me' cannot be reached", Command("help me"));
        }

        [TestMethod]
        public void Within_SharedCommand_IsBuiltFromTheInnerContext()
        {
            string? seen = null;
            CommandDefinition<string> shared = new CommandDefinition<string>
            {
                Command = "rooms list",
                Summary = "Lists rooms.",
                Offer = CommandOffer.CommandLineAndTool,
                Effect = CommandEffect.ReadOnly,
                Flags = new FlagDefinition[] { ThingCommand.Name },
                Create = (arguments, context) =>
                {
                    seen = $"{context} {arguments.Get(ThingCommand.Name)}";
                    return new BuiltCommand(arguments);
                },
            };

            CommandDefinition<int> outer = shared.Within<int>(number => $"context {number}");
            CommandLineNaming naming = new CommandLineNaming("app", new[] { outer });
            CommandBinder.Bind(outer, CommandLineInput.Read(outer, new[] { "--name", "x" }, naming), naming, () => 7);

            Assert.AreEqual("context 7 x", seen);
            Assert.AreEqual("app rooms list [--name <text>]", naming.Usage(outer));
        }

        [TestMethod]
        public void Within_EveryPropertySet_KeepsAllButHowItIsBuilt()
        {
            CommandDefinition<string> shared = new CommandDefinition<string>
            {
                Command = "rooms update",
                Summary = "Updates a room.",
                Offer = CommandOffer.ToolOnly,
                Effect = CommandEffect.Destructive,
                Positionals = new PositionalDefinition[] { Positional.Required("id") },
                Flags = new FlagDefinition[] { ThingCommand.Name },
                RequiresSomeFlag = true,
                Create = (arguments, _) => new BuiltCommand(arguments),
            };
            CommandDefinition<int> outer = shared.Within<int>(number => $"{number}");

            // Found by reflection, so that a property added to the definition is checked here without being remembered.
            foreach (PropertyInfo property in typeof(CommandDefinition).GetProperties().Where(property => property.CanWrite))
            {
                object? value = property.GetValue(shared);
                object? unset = property.PropertyType.IsValueType ? Activator.CreateInstance(property.PropertyType) : null;

                Assert.AreNotEqual(unset, value, $"Set {property.Name} above to something else than its default.");
                Assert.AreEqual(value, property.GetValue(outer), property.Name);
            }
        }

        private static void AssertRefused(string expected, params CommandDefinition<string>[] commands)
        {
            InvalidOperationException exception = Assert.ThrowsException<InvalidOperationException>(() => new CommandCatalog<string>(commands));

            StringAssert.Contains(exception.Message, expected);
        }

        private static CommandDefinition<string> Command(
            string words, CommandOffer offer = CommandOffer.CommandLineAndTool, params CommandArgument[] arguments)
        {
            return new CommandDefinition<string>
            {
                Command = words,
                Summary = "A test command.",
                Offer = offer,
                Effect = CommandEffect.ReadOnly,
                Positionals = arguments.OfType<PositionalDefinition>().ToArray(),
                Flags = arguments.OfType<FlagDefinition>().ToArray(),
                Create = (given, _) => new BuiltCommand(given),
            };
        }

        private static class DeclaredTooEarly
        {
#pragma warning disable CS8601 // The mistake under test, which the compiler warns of and a build may still ship.
            public static readonly CommandDefinition<string> Definition = new CommandDefinition<string>
            {
                Command = "rooms get",
                Summary = "A test command.",
                Offer = CommandOffer.CommandLineAndTool,
                Effect = CommandEffect.ReadOnly,
                Positionals = new PositionalDefinition[] { RoomId },
                Create = (given, _) => new BuiltCommand(given),
            };
#pragma warning restore CS8601

            private static readonly PositionalDefinition<string> RoomId = Positional.Required("roomId");
        }
    }
}
