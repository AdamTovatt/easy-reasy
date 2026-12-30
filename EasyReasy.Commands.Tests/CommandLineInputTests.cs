using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace EasyReasy.Commands.Tests
{
    [TestClass]
    public class CommandLineInputTests
    {
        private const string Usage =
            "Usage: app things change <thingId> <otherId>... [--name <text>] --kind <kind> [--count <number>] [--tag <tagId>]... [--archived] --body <file.json>";

        [TestMethod]
        public void Read_FlagsAmongPositionals_GivesEachArgumentItsValues()
        {
            CommandArguments arguments = Binding.FromCommandLine(
                ThingCommand.Definition,
                "--name", "Office", Binding.Id.ToString(), "--archived", "o1", "--tag", "t1", "o2", "--tag", "t2", "--kind", "k", "--count", "-3", "--body", "b.json");

            Assert.AreEqual(Binding.Id, arguments.Get(ThingCommand.ThingId));
            CollectionAssert.AreEqual(new[] { "o1", "o2" }, arguments.Get(ThingCommand.OtherIds).ToArray());
            Assert.AreEqual("Office", arguments.Get(ThingCommand.Name));
            Assert.AreEqual("k", arguments.Get(ThingCommand.Kind));
            Assert.AreEqual(-3, arguments.Get(ThingCommand.Count));
            CollectionAssert.AreEqual(new[] { "t1", "t2" }, arguments.Get(ThingCommand.Tags).ToArray());
            Assert.IsTrue(arguments.Get(ThingCommand.Archived));
        }

        [TestMethod]
        public void Read_OptionalFlagsLeftOut_ReadAsAbsent()
        {
            CommandArguments arguments = Binding.FromCommandLine(ThingCommand.Definition, Binding.Id.ToString(), "o", "--kind", "k", "--body", "b.json");

            Assert.IsNull(arguments.Get(ThingCommand.Name));
            Assert.IsNull(arguments.Get(ThingCommand.Count));
            Assert.AreEqual(0, arguments.Get(ThingCommand.Tags).Count);
            Assert.IsFalse(arguments.Get(ThingCommand.Archived));
        }

        [TestMethod]
        [DataRow("x o --nope", "Unknown argument '--nope'.")]
        [DataRow("x o --name", "Missing value for --name.")]
        [DataRow("x o --name a --name b", "--name was given more than once.")]
        [DataRow("x o --body a --body b", "--body was given more than once.")]
        [DataRow("x o --body b", "Missing --kind <kind>.")]
        [DataRow("x o --kind k", "Missing --body <file.json>.")]
        [DataRow("x --kind k --body b", "Wrong number of arguments.")]
        public void Read_LineTheCommandDoesNotTake_IsRefusedWithTheUsage(string line, string reason)
        {
            CommandException exception = Assert.ThrowsException<CommandException>(
                () => Binding.FromCommandLine(ThingCommand.Definition, line.Split(' ')));

            Assert.AreEqual($"{reason} {Usage}", exception.Message);
        }

        [TestMethod]
        public void Read_MorePositionalsThanDeclared_IsRefused()
        {
            CommandException exception = Assert.ThrowsException<CommandException>(
                () => Binding.FromCommandLine(Binding.Taking(Positional.Required("id")), "a", "b"));

            Assert.AreEqual("Wrong number of arguments. Usage: app test <id>", exception.Message);
        }

        [TestMethod]
        public void Read_BodyFile_IsReadAsWrittenWhenTheCommandReadsIt()
        {
            string path = Path.GetTempFileName();
            try
            {
                string json = "{ \"a\": null }\n";
                File.WriteAllText(path, json);

                RequestBody body = Binding.FromCommandLine(Binding.Taking(ThingCommand.Body), "--body", path).Get(ThingCommand.Body);

                Assert.AreEqual(json, body.Json);
                Assert.AreEqual(path, body.Origin.Subject);
                Assert.AreEqual("The body file's", body.Origin.Possessive);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [TestMethod]
        public void Read_NoSuchBodyFile_IsRefusedOnlyOnceTheBodyIsRead()
        {
            // So that an id refused before it is what the caller hears of, as it is in a tool call.
            string path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.json");
            CommandArguments arguments = Binding.FromCommandLine(Binding.Taking(ThingCommand.Body), "--body", path);

            CommandException exception = Assert.ThrowsException<CommandException>(() => arguments.Get(ThingCommand.Body));

            Assert.AreEqual($"No file at {path}.", exception.Message);
        }

        [TestMethod]
        public void Read_EmptyBodyPath_IsRefusedAsTheCallersMistake()
        {
            CommandArguments arguments = Binding.FromCommandLine(Binding.Taking(ThingCommand.Body), "--body", string.Empty);

            CommandException exception = Assert.ThrowsException<CommandException>(() => arguments.Get(ThingCommand.Body));

            Assert.AreEqual("An empty path names no file.", exception.Message);
        }

        [TestMethod]
        public void Read_BodyFileThatCannotBeRead_IsRefusedNamingIt()
        {
            string path = Path.GetTempFileName();
            try
            {
                // Held open with no sharing, which a reader is refused on every platform.
                using FileStream held = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                CommandArguments arguments = Binding.FromCommandLine(Binding.Taking(ThingCommand.Body), "--body", path);

                CommandException exception = Assert.ThrowsException<CommandException>(() => arguments.Get(ThingCommand.Body));

                StringAssert.StartsWith(exception.Message, $"{path} could not be read: ");
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}
