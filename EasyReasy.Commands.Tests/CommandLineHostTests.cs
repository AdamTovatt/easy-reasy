using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace EasyReasy.Commands.Tests
{
    [TestClass]
    public class CommandLineHostTests
    {
        private readonly CommandLineHost<List<string>> _host = new CommandLineHost<List<string>>(
            TestApplication.Catalog, new CommandLineOptions { Executable = "app", About = "Rooms." });

        private readonly List<string> _log = new List<string>();
        private readonly StringWriter _output = new StringWriter();
        private readonly StringWriter _error = new StringWriter();

        [TestMethod]
        public async Task RunAsync_CommandLineThatFits_PrintsTheJsonAlone()
        {
            Assert.AreEqual(0, await RunAsync("rooms", "rename", Binding.Id.ToString(), "--name", "Kök"));

            Assert.AreEqual($$"""{"roomId":"{{Binding.Id}}","name":"Kök"}""" + Environment.NewLine, _output.ToString());
            Assert.AreEqual(string.Empty, _error.ToString());
            Assert.AreEqual($"{Binding.Id} is Kök", _log.Single());
        }

        [TestMethod]
        public async Task RunAsync_WordsOfACommandAndOfItsGroup_RunsTheLongestMatch()
        {
            Assert.AreEqual(0, await RunAsync("rooms"));

            Assert.AreEqual("[]" + Environment.NewLine, _output.ToString());
        }

        [TestMethod]
        [DataRow("host", "Error: The server's own token was refused by http://127.0.0.1:5000.")]
        [DataRow("unreachable", "Error: could not reach the server: Connection refused (127.0.0.1:5000)")]
        [DataRow("unexpected", "Unexpected error: Broken at /srv/app.")]
        public async Task RunAsync_AnyFailure_PrintsTheFullMessageAndExitsWithOne(string failure, string expected)
        {
            Assert.AreEqual(1, await RunAsync("fail", "--failure", failure));

            Assert.AreEqual(expected + Environment.NewLine, _error.ToString());
            Assert.AreEqual(string.Empty, _output.ToString());
        }

        [TestMethod]
        [DataRow("nope", "Error: Unknown command 'nope'. Run 'app help'.")]
        [DataRow("logs", "Error: 'app logs' needs one of: export. Run 'app help logs'.")]
        [DataRow("help nope", "Error: No commands under 'nope'. Run 'app help'.")]
        [DataRow("rooms rename x", "Error: Missing --name <text>. Usage: app rooms rename <roomId> --name <text>")]
        public async Task RunAsync_LineNoCommandTakes_SaysWhatToDoInstead(string line, string expected)
        {
            Assert.AreEqual(1, await RunAsync(line.Split(' ')));

            Assert.AreEqual(expected + Environment.NewLine, _error.ToString());
        }

        [TestMethod]
        public async Task RunAsync_ArgumentTheCommandRefuses_MakesNoContext()
        {
            string[] args = { "rooms", "rename", "x", "--name", "y" };

            Assert.AreEqual(1, await _host.RunAsync(args, () => throw new InvalidOperationException("Not logged in."), _output, _error, CancellationToken.None));

            StringAssert.StartsWith(_error.ToString(), "Error: roomId takes an id (a GUID), not 'x'.");
        }

        [TestMethod]
        public async Task RunAsync_CancelledBeforeItStarts_DoesNotRunTheCommand()
        {
            string[] args = { "rooms", "rename", Binding.Id.ToString(), "--name", "y" };

            Assert.AreEqual(1, await _host.RunAsync(args, () => _log, _output, _error, new CancellationToken(canceled: true)));

            Assert.AreEqual(0, _log.Count);
        }

        [TestMethod]
        public async Task RunAsync_ToolOnlyCommand_IsNotOneOfTheClis()
        {
            Assert.AreEqual(1, await RunAsync("rooms", "view"));

            // It is read as the command 'rooms' given an argument.
            StringAssert.StartsWith(_error.ToString(), "Error: Wrong number of arguments. Usage: app rooms");
        }

        [TestMethod]
        public async Task RunAsync_CommandAnsweringAFile_IsRefusedRatherThanDropped()
        {
            CommandDefinition<List<string>> view = new CommandDefinition<List<string>>
            {
                Command = "view",
                Summary = "Offered in a CLI by mistake.",
                Offer = CommandOffer.CommandLineAndTool,
                Effect = CommandEffect.ReadOnly,
                Create = TestApplication.View.Create,
            };
            CommandLineHost<List<string>> host = new CommandLineHost<List<string>>(
                new CommandCatalog<List<string>>(new[] { view }), new CommandLineOptions { Executable = "app", About = "Rooms." });

            Assert.AreEqual(1, await host.RunAsync(new[] { "view" }, () => _log, _output, _error, CancellationToken.None));

            StringAssert.Contains(_error.ToString(), "answered with a file, a.png, which the CLI cannot print");
        }

        [TestMethod]
        [DataRow("", new[] { "app rooms rename <roomId> --name <text>", "app rooms", "app logs export", "app fail --failure <kind>" })]
        [DataRow("help", new[] { "app rooms rename <roomId> --name <text>", "app rooms", "app logs export", "app fail --failure <kind>" })]
        [DataRow("help rooms", new[] { "app rooms rename <roomId> --name <text>", "app rooms" })]
        [DataRow("rooms rename --help", new[] { "app rooms rename <roomId> --name <text>" })]
        [DataRow("logs export -h", new[] { "app logs export" })]
        public async Task RunAsync_HelpAskedFor_ListsThoseCommandsWithoutMakingAContext(string line, string[] expectedUsages)
        {
            string[] args = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            Assert.AreEqual(0, await _host.RunAsync(args, () => throw new InvalidOperationException("Not logged in."), _output, _error, CancellationToken.None));

            using JsonDocument help = JsonDocument.Parse(_output.ToString());
            Assert.AreEqual("Rooms.", help.RootElement.GetProperty("about").GetString());
            CollectionAssert.AreEqual(
                expectedUsages,
                help.RootElement.GetProperty("commands").EnumerateArray().Select(command => command.GetProperty("usage").GetString()).ToArray());
        }

        private Task<int> RunAsync(params string[] args)
        {
            return _host.RunAsync(args, () => _log, _output, _error, CancellationToken.None);
        }
    }
}
