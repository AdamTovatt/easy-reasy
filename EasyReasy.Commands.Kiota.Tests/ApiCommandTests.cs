using System.Net;
using System.Text.Json.Nodes;
using EasyReasy.Commands.Kiota.Tests.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace EasyReasy.Commands.Kiota.Tests
{
    /// <summary>
    /// Each shape of command: which calls it makes, in which order and over one connection, what it answers, and that a call
    /// that goes wrong is its last.
    /// </summary>
    [TestClass]
    public class ApiCommandTests
    {
        private const string Written = """{ "notes": null, "year": 3 }""";

        [TestMethod]
        [DataRow("Model", """{"year":1}""", "read")]
        [DataRow("Models", """[{"year":1},{"year":2}]""", "list")]
        [DataRow("Values", """["Kök","Hall"]""", "names")]
        [DataRow("WriteThenRead", """{"year":1}""", "write", "answer released", "read")]
        [DataRow("WriteThenReport", """{"deleted":true}""", "write", "answer released")]
        [DataRow("ReadThenUpdate", """{"year":2}""", "read", "write over 1", "answer released", "read")]
        [DataRow("SendForModel", """{"year":3}""", "request for 3")]
        [DataRow("SendForModels", """[{"year":3}]""", "request for 3")]
        [DataRow("SendThenRead", """{"year":1}""", "request for 3", "read")]
        [DataRow("Run", "\"api.test\"")]
        public async Task ExecuteAsync_EveryShape_MakesItsCallsInOrderAndAnswers(string shape, string expected, params string[] calls)
        {
            ScriptedApi server = new ScriptedApi(HttpStatusCode.OK, shape == "SendForModels" ? """[{"year":3}]""" : """{"year":3}""");
            OrderConnector connector = new OrderConnector(server);
            ICommand command = Command(shape, connector);
            Assert.AreEqual(0, connector.Steps.Count, "Nothing is opened before the command runs.");

            CommandResult result = await command.ExecuteAsync(CancellationToken.None);

            Assert.AreEqual(expected, result.Json);
            AssertSteps(connector, calls);
            Assert.AreEqual(shape.StartsWith("Send", StringComparison.Ordinal) ? Written : null, server.SentBody);
        }

        [TestMethod]
        [DataRow("Model", "read")]
        [DataRow("Models", "list")]
        [DataRow("Values", "names")]
        [DataRow("WriteThenRead", "write", "answer released", "read")]
        [DataRow("ReadThenUpdate", "read")]
        [DataRow("ReadThenUpdate", "read", "write over 1", "answer released", "read")]
        [DataRow("SendForModel", "request for 3")]
        [DataRow("SendForModels", "request for 3")]
        [DataRow("SendThenRead", "request for 3", "read")]
        public async Task ExecuteAsync_LastCallAnswersNothing_IsRefused(string shape, params string[] calls)
        {
            OrderConnector connector = AtLastOf(calls, api => api.AnswersNothing = true);

            CommandException exception = await Assert.ThrowsExceptionAsync<CommandException>(
                () => Command(shape, connector).ExecuteAsync(CancellationToken.None));

            Assert.AreEqual("The server answered without the content the API promises.", exception.Message);
            AssertSteps(connector, calls);
        }

        [TestMethod]
        [DataRow("Model", "read")]
        [DataRow("Models", "list")]
        [DataRow("Values", "names")]
        [DataRow("WriteThenRead", "write")]
        [DataRow("WriteThenRead", "write", "answer released", "read")]
        [DataRow("WriteThenReport", "write")]
        [DataRow("ReadThenUpdate", "read")]
        [DataRow("ReadThenUpdate", "read", "write over 1")]
        [DataRow("ReadThenUpdate", "read", "write over 1", "answer released", "read")]
        [DataRow("SendThenRead", "request for 3", "read")]
        public async Task ExecuteAsync_LastCallFails_MakesNoOther(string shape, params string[] calls)
        {
            CommandException failure = new CommandException("The order is locked.");
            OrderConnector connector = AtLastOf(calls, _ => throw failure);

            Assert.AreSame(failure, await Assert.ThrowsExceptionAsync<CommandException>(
                () => Command(shape, connector).ExecuteAsync(CancellationToken.None)));
            AssertSteps(connector, calls);
        }

        [TestMethod]
        [DataRow("SendForModel")]
        [DataRow("SendForModels")]
        [DataRow("SendThenRead")]
        public async Task ExecuteAsync_BodyRefused_MakesNoOtherCall(string shape)
        {
            OrderConnector connector = new OrderConnector(new ScriptedApi(HttpStatusCode.Conflict, "Locked."));

            await Assert.ThrowsExceptionAsync<ApiRefusedException>(() => Command(shape, connector).ExecuteAsync(CancellationToken.None));

            AssertSteps(connector, "request for 3");
        }

        [TestMethod]
        [DataRow("Model", "read")]
        [DataRow("Models", "list")]
        [DataRow("Values", "names")]
        [DataRow("WriteThenRead", "write")]
        [DataRow("WriteThenRead", "write", "answer released", "read")]
        [DataRow("WriteThenReport", "write")]
        [DataRow("ReadThenUpdate", "read")]
        [DataRow("ReadThenUpdate", "read", "write over 1")]
        [DataRow("ReadThenUpdate", "read", "write over 1", "answer released", "read")]
        [DataRow("SendForModel", "request for 3")]
        [DataRow("SendForModels", "request for 3")]
        [DataRow("SendThenRead", "request for 3")]
        [DataRow("SendThenRead", "request for 3", "read")]
        public async Task ExecuteAsync_CancelledDuringTheLastCall_StopsThere(string shape, params string[] calls)
        {
            using CancellationTokenSource source = new CancellationTokenSource();
            OrderConnector connector = AtLastOf(calls, _ => source.Cancel());

            Task run = Command(shape, connector).ExecuteAsync(source.Token);
            await Task.WhenAny(run);

            Assert.IsTrue(run.IsCanceled, $"{run.Status}");
            Assert.AreEqual(source.Token, connector.Token);
            AssertSteps(connector, calls);
        }

        private static ICommand Command(string shape, IOrderConnector connector)
        {
            JsonBody<Order> body = new RequestBody(Written, RequestBodyOrigin.Inline).ReadAs(Order.CreateFromDiscriminatorValue);

            return shape switch
            {
                "Model" => ApiCommand.Model(connector, (api, token) => api.ReadAsync(token)),
                "Models" => ApiCommand.Models(connector, (api, token) => api.ListAsync(token)),
                "Values" => ApiCommand.Values(connector, (api, token) => api.NamesAsync(token)),
                "WriteThenRead" => ApiCommand.WriteThenRead(connector, (api, token) => api.WriteAsync("write", token), (api, token) => api.ReadAsync(token)),
                "WriteThenReport" => ApiCommand.WriteThenReport(
                    connector, (api, token) => api.WriteAsync("write", token), new JsonObject { ["deleted"] = true }),
                "ReadThenUpdate" => ApiCommand.ReadThenUpdate(
                    connector, (api, token) => api.ReadAsync(token), (api, stored, token) => api.WriteAsync($"write over {stored.Year}", token)),
                "SendForModel" => ApiCommand.SendForModel(connector, body, (api, model) => api.Request(model), Order.CreateFromDiscriminatorValue),
                "SendForModels" => ApiCommand.SendForModels(connector, body, (api, model) => api.Request(model), Order.CreateFromDiscriminatorValue),
                "SendThenRead" => ApiCommand.SendThenRead(connector, body, (api, model) => api.Request(model), (api, token) => api.ReadAsync(token)),
                "Run" => ApiCommand.Run(connector, (connection, _) => Task.FromResult(new CommandResult($"\"{connection.Server}\""))),
                _ => throw new ArgumentOutOfRangeException(nameof(shape), shape, "No such shape."),
            };
        }

        /// <summary>
        /// A connector doing <paramref name="action"/> as the last of <paramref name="calls"/> is made.
        /// </summary>
        private static OrderConnector AtLastOf(string[] calls, Action<OrderApi> action)
        {
            int last = calls.Count(call => call != "answer released");

            return new OrderConnector(new ScriptedApi(HttpStatusCode.NoContent, string.Empty))
            {
                OnCall = (api, count) =>
                {
                    if (count == last)
                    {
                        action(api);
                    }
                },
            };
        }

        private static void AssertSteps(OrderConnector connector, params string[] calls)
        {
            CollectionAssert.AreEqual(
                new[] { "connect" }.Concat(calls).Append("dispose").ToArray(), connector.Steps, string.Join(", ", connector.Steps));
        }
    }
}
