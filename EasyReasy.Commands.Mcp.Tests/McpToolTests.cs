using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace EasyReasy.Commands.Mcp.Tests
{
    /// <summary>
    /// A catalog's commands as an MCP client meets them, on a real server.
    /// </summary>
    [TestClass]
    public class McpToolTests
    {
        /// <summary>
        /// What fits in 5 MB (5,242,880 bytes) of base64, four characters for every three bytes.
        /// </summary>
        private const int LargestImage = 3_932_160;

        private static readonly FlagDefinition<RequestBody> Body = Flag.Body();

        [TestMethod]
        public async Task ListTools_Catalog_ListsWhatIsOfferedAsAToolAsTheToolHostDescribesIt()
        {
            CommandCatalog<string> catalog = new CommandCatalog<string>(new[]
            {
                Command("notes list", CommandEffect.ReadOnly),
                Command("notes add", CommandEffect.Changes, flag: Body),
                Command("notes delete", CommandEffect.Destructive),
                Command("login", CommandEffect.Changes, CommandOffer.CommandLineOnly),
            });
            await using McpHost host = await McpHost.StartAsync(catalog, _ => "context");

            Dictionary<string, Tool> served = (await host.Client.ListToolsAsync()).ToDictionary(tool => tool.Name, tool => tool.ProtocolTool);

            CollectionAssert.AreEquivalent(new[] { "notes_list", "notes_add", "notes_delete" }, served.Keys);

            foreach (CommandTool<string> tool in new ToolHost<string>(catalog).Tools)
            {
                Assert.AreEqual(tool.Description, served[tool.Name].Description);
                Assert.IsTrue(JsonNode.DeepEquals(
                    JsonNode.Parse(tool.InputSchema.GetRawText()), JsonNode.Parse(served[tool.Name].InputSchema.GetRawText())));
                Assert.AreEqual(tool.Effect == CommandEffect.ReadOnly, served[tool.Name].Annotations?.ReadOnlyHint);
                Assert.AreEqual(tool.Effect == CommandEffect.Destructive, served[tool.Name].Annotations?.DestructiveHint);
            }
        }

        [TestMethod]
        public async Task CallTool_InlineBody_ReachesTheCommandAsWritten()
        {
            JsonElement body = JsonDocument.Parse("""{"text":null,"count":1.50}""").RootElement;

            CallToolResult result = await CallAsync(
                Command("notes add", CommandEffect.Changes, flag: Body, run: arguments => new CommandResult(arguments.Get(Body).Json)),
                new Dictionary<string, object?> { ["body"] = body });

            Assert.AreNotEqual(true, result.IsError);
            Assert.AreEqual("""{"text":null,"count":1.50}""", TextOf(result));
        }

        [TestMethod]
        public async Task CallTool_ContextFactory_IsGivenTheCallerAndTheRequestsServices()
        {
            CommandCatalog<string> catalog = new CommandCatalog<string>(new[]
            {
                new CommandDefinition<string>
                {
                    Command = "whoami",
                    Summary = "Say who is calling.",
                    Offer = CommandOffer.ToolOnly,
                    Effect = CommandEffect.ReadOnly,
                    Create = (_, context) => new DelegateCommand(() => new CommandResult($"\"{context}\"")),
                },
            });
            await using McpHost host = await McpHost.StartAsync(
                catalog,
                call => $"{call.User?.Identity?.Name} {call.Services.GetRequiredService<RequestNote>().Text}",
                context =>
                {
                    context.User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.Name, "Åsa") }, "test"));
                    context.RequestServices.GetRequiredService<RequestNote>().Text = "from this request";
                },
                services => services.AddScoped<RequestNote>());

            Assert.AreEqual("\"Åsa from this request\"", TextOf(await host.Client.CallToolAsync("whoami")));
        }

        [TestMethod]
        public async Task CallTool_ErrorWrittenForTheCaller_IsAnsweredAndNotLogged()
        {
            await using McpHost host = await McpHost.StartAsync(Failing(new CommandException("The note is locked.")), _ => "context");

            CallToolResult result = await host.Client.CallToolAsync("fail");

            Assert.AreEqual(true, result.IsError);
            Assert.AreEqual("Error: The note is locked.", TextOf(result));
            Assert.AreEqual(0, host.Logs.OfTools.Count);
        }

        [TestMethod]
        public async Task CallTool_AnyOtherFailure_AnswersAGenericLineAndLogsTheCause()
        {
            await using McpHost host = await McpHost.StartAsync(
                Failing(new CommandException("The token was refused by http://127.0.0.1:5000.") { IsForRemoteCaller = false }), _ => "context");

            CallToolResult result = await host.Client.CallToolAsync("fail");

            Assert.AreEqual(true, result.IsError);
            Assert.AreEqual(ToolCallOutcome.FailedOnTheHost, TextOf(result));
            RecordingLoggerProvider.LoggedFailure logged = host.Logs.OfTools.Single();
            Assert.AreEqual(LogLevel.Error, logged.Level);
            StringAssert.Contains(logged.Message, "fail");
            StringAssert.Contains(logged.Message, "Error: The token was refused by http://127.0.0.1:5000.");
            Assert.IsInstanceOfType<CommandException>(logged.Exception);
        }

        [TestMethod]
        public async Task CallTool_UnexpectedException_AnswersAGenericLineAndLogsTheException()
        {
            await using McpHost host = await McpHost.StartAsync(Failing(new InvalidOperationException("No row in table notes.")), _ => "context");

            CallToolResult result = await host.Client.CallToolAsync("fail");

            Assert.AreEqual(true, result.IsError);
            Assert.AreEqual(1, result.Content.Count);
            Assert.AreEqual(ToolCallOutcome.FailedOnTheHost, TextOf(result));
            RecordingLoggerProvider.LoggedFailure logged = host.Logs.OfTools.Single();
            Assert.IsInstanceOfType<InvalidOperationException>(logged.Exception);
            Assert.AreEqual("No row in table notes.", logged.Exception.Message);
        }

        [TestMethod]
        public async Task CallTool_ImageAModelReads_IsAnsweredAsAnImage()
        {
            byte[] content = new byte[LargestImage];
            content[0] = 3;
            content[^1] = 7;

            CallToolResult result = await CallAsync(Answering(new CommandFile("a.png", "image/png", content)));

            Assert.AreEqual("{}", TextOf(result));
            ImageContentBlock image = (ImageContentBlock)result.Content[1];
            Assert.AreEqual("image/png", image.MimeType);
            CollectionAssert.AreEqual(content, image.DecodedData.ToArray());
        }

        [TestMethod]
        [DataRow("reçu été #1.pdf", "application/pdf", 4, "sample://files/re%C3%A7u%20%C3%A9t%C3%A9%20%231.pdf")]
        [DataRow("logo.svg", "image/svg+xml", 4, "sample://files/logo.svg")]
        [DataRow("large.jpg", "image/jpeg", LargestImage + 1, "sample://files/large.jpg")]
        public async Task CallTool_AnyOtherFile_IsAnsweredAsAResourceNamedAsTheFile(string name, string contentType, int size, string expectedUri)
        {
            byte[] content = new byte[size];
            content[^1] = 7;

            CallToolResult result = await CallAsync(Answering(new CommandFile(name, contentType, content)));

            BlobResourceContents resource = (BlobResourceContents)((EmbeddedResourceBlock)result.Content[1]).Resource;
            Assert.AreEqual(expectedUri, resource.Uri);
            Assert.AreEqual(contentType, resource.MimeType);
            CollectionAssert.AreEqual(content, resource.DecodedData.ToArray());
        }

        [TestMethod]
        [DataRow("")]
        [DataRow("my app")]
        [DataRow("app://")]
        public void WithCommands_SchemeThatIsNone_IsRefusedAtStartup(string scheme)
        {
            IMcpServerBuilder builder = new ServiceCollection().AddMcpServer();

            Assert.ThrowsException<ArgumentException>(() => builder.WithCommands(Failing(new CommandException("x")), _ => "context", scheme));
        }

        private static async Task<CallToolResult> CallAsync(CommandDefinition<string> command, Dictionary<string, object?>? arguments = null)
        {
            await using McpHost host = await McpHost.StartAsync(new CommandCatalog<string>(new[] { command }), _ => "context");
            return await host.Client.CallToolAsync(command.Command.Replace(' ', '_'), arguments);
        }

        private static CommandCatalog<string> Failing(Exception failure)
        {
            return new CommandCatalog<string>(new[] { Command("fail", CommandEffect.ReadOnly, run: _ => throw failure) });
        }

        private static CommandDefinition<string> Answering(CommandFile file)
        {
            return Command("view", CommandEffect.ReadOnly, CommandOffer.ToolOnly, run: _ => new CommandResult("{}") { File = file });
        }

        private static CommandDefinition<string> Command(
            string words,
            CommandEffect effect,
            CommandOffer offer = CommandOffer.CommandLineAndTool,
            FlagDefinition? flag = null,
            Func<CommandArguments, CommandResult>? run = null)
        {
            return new CommandDefinition<string>
            {
                Command = words,
                Summary = $"Runs {words}.",
                Offer = offer,
                Effect = effect,
                Flags = flag == null ? Array.Empty<FlagDefinition>() : new[] { flag },
                Create = (arguments, _) => new DelegateCommand(() => run?.Invoke(arguments) ?? new CommandResult("{}")),
            };
        }

        private static string TextOf(CallToolResult result)
        {
            return ((TextContentBlock)result.Content[0]).Text;
        }

        private sealed class RequestNote
        {
            public string? Text { get; set; }
        }

        private sealed class DelegateCommand : ICommand
        {
            private readonly Func<CommandResult> _run;

            public DelegateCommand(Func<CommandResult> run)
            {
                _run = run;
            }

            public Task<CommandResult> ExecuteAsync(CancellationToken cancellationToken)
            {
                return Task.FromResult(_run());
            }
        }
    }
}
