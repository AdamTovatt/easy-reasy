using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace EasyReasy.Commands.Tests
{
    [TestClass]
    public class CommandLineHostTests
    {
        private readonly CommandLineHost<List<string>> _host = Host(TestApplication.Catalog);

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
        [DataRow("timeout", "Unexpected error: The request timed out.")]
        [DataRow("cancelled", "Unexpected error: The call was cancelled.")]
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

            Assert.AreEqual(130, await _host.RunAsync(args, () => _log, _output, _error, new CancellationToken(canceled: true)));

            Assert.AreEqual(0, _log.Count);
            Assert.AreEqual(string.Empty, _output.ToString());
            Assert.AreEqual(string.Empty, _error.ToString());
        }

        [TestMethod]
        public async Task RunAsync_CancelledWhileItRuns_PrintsNothingAndExitsAsAShellExpects()
        {
            using CancellationTokenSource stop = new CancellationTokenSource();

            int exitCode = await RunCancelledAsync(stop, token => token.ThrowIfCancellationRequested());

            Assert.AreEqual(130, exitCode);
            Assert.AreEqual(string.Empty, _output.ToString());
            Assert.AreEqual(string.Empty, _error.ToString());
        }

        [TestMethod]
        public async Task RunAsync_CancelledThroughATokenOfTheCommandsOwn_CountsAsTheCallersCancel()
        {
            using CancellationTokenSource stop = new CancellationTokenSource();

            int exitCode = await RunCancelledAsync(stop, token =>
            {
                using CancellationTokenSource limited = CancellationTokenSource.CreateLinkedTokenSource(token);
                limited.Token.ThrowIfCancellationRequested();
            });

            Assert.AreEqual(130, exitCode);
            Assert.AreEqual(string.Empty, _error.ToString());
        }

        [TestMethod]
        public async Task RunAsync_FailureOfItsOwnAfterACancel_IsStillPrinted()
        {
            using CancellationTokenSource stop = new CancellationTokenSource();

            int exitCode = await RunCancelledAsync(stop, _ => throw new CommandException("Half of it was saved."));

            Assert.AreEqual(1, exitCode);
            Assert.AreEqual("Error: Half of it was saved." + Environment.NewLine, _error.ToString());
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
            CommandLineHost<List<string>> host = Host(new CommandCatalog<List<string>>(new[] { view }));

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

        private static CommandLineHost<List<string>> Host(CommandCatalog<List<string>> catalog)
        {
            return new CommandLineHost<List<string>>(catalog, new CommandLineOptions { Executable = "app", About = "Rooms." });
        }

        /// <summary>
        /// Runs a command that is cancelled as it runs and then does <paramref name="afterCancellation"/>.
        /// </summary>
        private Task<int> RunCancelledAsync(CancellationTokenSource stop, Action<CancellationToken> afterCancellation)
        {
            CommandDefinition<List<string>> command = TestApplication.Simple("wait", CommandOffer.CommandLineOnly, token =>
            {
                stop.Cancel();
                afterCancellation(token);
                return new CommandResult("{}");
            });
            CommandLineHost<List<string>> host = Host(new CommandCatalog<List<string>>(new[] { command }));

            return host.RunAsync(new[] { "wait" }, () => _log, _output, _error, stop.Token);
        }

        private Task<int> RunAsync(params string[] args)
        {
            return _host.RunAsync(args, () => _log, _output, _error, CancellationToken.None);
        }
    }
}
