using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace EasyReasy.Commands.Tests
{
    [TestClass]
    public class ToolHostTests
    {
        private readonly ToolHost<List<string>> _host = new ToolHost<List<string>>(TestApplication.Catalog);
        private readonly List<string> _log = new List<string>();

        [TestMethod]
        public void Tools_Catalog_AreTheCommandsOfferedAsTools()
        {
            CollectionAssert.AreEqual(new[] { "rooms_rename", "rooms", "rooms_view", "fail" }, _host.Tools.Select(tool => tool.Name).ToArray());
        }

        [TestMethod]
        public void Tools_Command_IsDescribedByItsDefinition()
        {
            CommandTool<List<string>> tool = _host.Tools[0];

            Assert.AreEqual("Rename a room.\nUsage: rooms_rename(roomId, name: <text>)", tool.Description);
            Assert.AreEqual(CommandEffect.Changes, tool.Effect);
        }

        [TestMethod]
        [DataRow(CommandEffect.ReadOnly, "Clear a room.\nUsage: rooms_clear()")]
        [DataRow(CommandEffect.Changes, "Clear a room.\nUsage: rooms_clear()")]
        [DataRow(CommandEffect.Destructive, "Clear a room.\nDestructive: this cannot be undone.\nUsage: rooms_clear()")]
        public void Description_Command_SaysWhenItIsDestructive(CommandEffect effect, string expected)
        {
            CommandDefinition<string> command = new CommandDefinition<string>
            {
                Command = "rooms clear",
                Summary = "Clear a room.",
                Offer = CommandOffer.CommandLineAndTool,
                Effect = effect,
                Create = (arguments, _) => new BuiltCommand(arguments),
            };

            Assert.AreEqual(expected, new ToolHost<string>(new CommandCatalog<string>(new[] { command })).Tools[0].Description);
        }

        [TestMethod]
        public void InputSchema_EveryKindOfArgument_IsTypedAsACallGivesIt()
        {
            JsonElement schema = new ToolHost<string>(new CommandCatalog<string>(new[] { ThingCommand.Definition })).Tools[0].InputSchema;

            JsonNode? expected = JsonNode.Parse("""
                {
                  "type": "object",
                  "properties": {
                    "thingId": { "type": "string", "description": "thingId" },
                    "otherId": { "type": "array", "items": { "type": "string" }, "description": "otherId", "minItems": 1 },
                    "name": { "type": "string", "description": "text" },
                    "kind": { "type": "string", "description": "kind" },
                    "count": { "type": "string", "description": "number" },
                    "tag": { "type": "array", "items": { "type": "string" }, "description": "tagId" },
                    "archived": { "type": "boolean" },
                    "body": { "type": "object", "description": "The request body, as a JSON object." }
                  },
                  "additionalProperties": false,
                  "required": ["thingId", "otherId", "kind", "body"]
                }
                """);
            Assert.IsTrue(JsonNode.DeepEquals(expected, JsonNode.Parse(schema.GetRawText())), schema.GetRawText());
        }

        [TestMethod]
        public void InputSchema_NothingRequired_LeavesRequiredOut()
        {
            Assert.IsFalse(_host.Tools[1].InputSchema.TryGetProperty("required", out _));
        }

        [TestMethod]
        public async Task RunAsync_CallThatFits_RunsTheCommandInItsContext()
        {
            ToolCallOutcome outcome = await CallAsync("rooms_rename", $$"""{"roomId":"{{Binding.Id}}","name":"Kök"}""");

            Assert.IsFalse(outcome.IsError);
            Assert.AreEqual($$"""{"roomId":"{{Binding.Id}}","name":"Kök"}""", outcome.Text);
            Assert.AreEqual($"{Binding.Id} is Kök", _log.Single());
        }

        [TestMethod]
        public async Task RunAsync_CommandAnsweringAFile_CarriesIt()
        {
            Assert.AreEqual("a.png", (await CallAsync("rooms_view", "{}")).File?.Name);
        }

        [TestMethod]
        public async Task RunAsync_ArgumentTheCommandRefuses_IsAnErrorForTheCaller()
        {
            ToolCallOutcome outcome = await CallAsync("rooms_rename", """{"roomId":"x","name":"y"}""");

            Assert.IsTrue(outcome.IsError);
            Assert.AreEqual("Error: roomId takes an id (a GUID), not 'x'. Usage: rooms_rename(roomId, name: <text>)", outcome.Text);
            Assert.IsNull(outcome.HostFailure);
            Assert.AreEqual(0, _log.Count);
        }

        [TestMethod]
        public async Task RunAsync_ErrorWrittenForTheCaller_IsShown()
        {
            ToolCallOutcome outcome = await CallAsync("fail", """{"failure":"refused"}""");

            Assert.AreEqual("Error: The room is locked.", outcome.Text);
            Assert.IsNull(outcome.HostFailure);
        }

        [TestMethod]
        [DataRow("host", typeof(CommandException), "The server's own token was refused by http://127.0.0.1:5000.")]
        [DataRow("unreachable", typeof(HttpRequestException), "Connection refused (127.0.0.1:5000)")]
        [DataRow("timeout", typeof(TaskCanceledException), "The request timed out.")]
        [DataRow("unexpected", typeof(InvalidOperationException), "Broken at /srv/app.")]
        public async Task RunAsync_AnyOtherFailure_IsTheHostsToLogAndNotShown(string failure, Type expectedType, string expectedMessage)
        {
            ToolCallOutcome outcome = await CallAsync("fail", $$"""{"failure":"{{failure}}"}""");

            Assert.IsTrue(outcome.IsError);
            Assert.AreEqual(ToolCallOutcome.FailedOnTheHost, outcome.Text);
            Assert.AreEqual(expectedType, outcome.HostFailure?.GetType());
            Assert.AreEqual(expectedMessage, outcome.HostFailure?.Message);
        }

        [TestMethod]
        public async Task RunAsync_ContextThatCannotBeMade_IsAnsweredAsAFailure()
        {
            CommandTool<List<string>> tool = _host.Tools.Single(tool => tool.Name == "rooms");

            InvalidOperationException failure = new InvalidOperationException("No user.");

            ToolCallOutcome outcome = await tool.RunAsync(null, () => throw failure, CancellationToken.None);

            Assert.AreEqual(ToolCallOutcome.FailedOnTheHost, outcome.Text);
            Assert.AreSame(failure, outcome.HostFailure);
        }

        [TestMethod]
        public async Task RunAsync_ArgumentTheCommandRefuses_MakesNoContext()
        {
            CommandTool<List<string>> tool = _host.Tools.Single(tool => tool.Name == "rooms_rename");
            Dictionary<string, JsonElement>? arguments = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>("""{"roomId":"x","name":"y"}""");

            ToolCallOutcome outcome = await tool.RunAsync(arguments, () => throw new InvalidOperationException("No user."), CancellationToken.None);

            StringAssert.StartsWith(outcome.Text, "Error: roomId takes an id (a GUID), not 'x'.");
        }

        [TestMethod]
        public async Task RunAsync_CancelledBeforeItStarts_DoesNotRunTheCommand()
        {
            await Assert.ThrowsExceptionAsync<OperationCanceledException>(() => CallAsync(
                "rooms_rename", $$"""{"roomId":"{{Binding.Id}}","name":"x"}""", new CancellationToken(canceled: true)));

            Assert.AreEqual(0, _log.Count);
        }

        [TestMethod]
        public async Task RunAsync_CancelledWhileItRuns_StopsTheCommandAndThrows()
        {
            using CancellationTokenSource caller = new CancellationTokenSource();
            WaitingCommand command = new WaitingCommand();
            CommandDefinition<string> definition = new CommandDefinition<string>
            {
                Command = "wait",
                Summary = "Wait until cancelled.",
                Offer = CommandOffer.ToolOnly,
                Effect = CommandEffect.ReadOnly,
                Create = (_, _) => command,
            };
            CommandTool<string> tool = new ToolHost<string>(new CommandCatalog<string>(new[] { definition })).Tools.Single();

            Task<ToolCallOutcome> call = tool.RunAsync(null, () => "context", caller.Token);
            await command.Started;
            caller.Cancel();

            // Bounded, since a command given another token would wait for ever.
            await Assert.ThrowsExceptionAsync<TaskCanceledException>(() => call.WaitAsync(TimeSpan.FromSeconds(30)));
        }

        private Task<ToolCallOutcome> CallAsync(string tool, string arguments, CancellationToken cancellationToken = default)
        {
            return _host.Tools.Single(candidate => candidate.Name == tool)
                .RunAsync(JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(arguments), () => _log, cancellationToken);
        }

        private sealed class WaitingCommand : ICommand
        {
            private readonly TaskCompletionSource _started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            public Task Started => _started.Task;

            public async Task<CommandResult> ExecuteAsync(CancellationToken cancellationToken)
            {
                _started.SetResult();
                await Task.Delay(Timeout.Infinite, cancellationToken);
                return new CommandResult("{}");
            }
        }
    }
}
