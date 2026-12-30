using System.Diagnostics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace EasyReasy.Commands.Mcp.Tests
{
    /// <summary>
    /// One command of an application, run from a command line and as an MCP tool, each in a process of its own.
    /// </summary>
    [TestClass]
    public class SampleApplicationTests
    {
        private const string Greeting = """{"greeting":"Hello Åsa! Hello Åsa!"}""";

        [TestMethod]
        [Timeout(60_000)]
        public async Task OneCommand_FromACommandLineAndAsATool_AnswersTheSame()
        {
            using Process commandLine = Start("people", "greet", "Åsa", "--times", "2");
            string printed = await commandLine.StandardOutput.ReadToEndAsync();
            await commandLine.WaitForExitAsync();

            using Process server = Start("serve");
            try
            {
                string url = await server.StandardOutput.ReadLineAsync() ?? throw new InvalidOperationException("The server did not start.");
                await using McpClient client = await McpClient.CreateAsync(
                    new HttpClientTransport(new HttpClientTransportOptions { Endpoint = new Uri($"{url}/mcp") }));

                McpClientTool tool = (await client.ListToolsAsync()).Single();
                CallToolResult answer = await client.CallToolAsync(
                    tool.Name, new Dictionary<string, object?> { ["name"] = "Åsa", ["times"] = "2" });

                Assert.AreEqual(0, commandLine.ExitCode);
                Assert.AreEqual(Greeting, printed.TrimEnd());
                Assert.AreEqual("people_greet", tool.Name);
                Assert.AreEqual(Greeting, ((TextContentBlock)answer.Content.Single()).Text);
            }
            finally
            {
                server.Kill();
            }
        }

        private static Process Start(params string[] args)
        {
            ProcessStartInfo start = new ProcessStartInfo("dotnet")
            {
                RedirectStandardOutput = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8,
            };
            start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "SampleApplication.dll"));

            foreach (string arg in args)
            {
                start.ArgumentList.Add(arg);
            }

            return Process.Start(start) ?? throw new InvalidOperationException("The application did not start.");
        }
    }
}
