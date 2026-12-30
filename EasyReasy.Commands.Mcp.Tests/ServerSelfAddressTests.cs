using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace EasyReasy.Commands.Mcp.Tests
{
    [TestClass]
    public class ServerSelfAddressTests
    {
        [TestMethod]
        [DataRow("http://+:80", "http://127.0.0.1")]
        [DataRow("http://*:5196", "http://127.0.0.1:5196")]
        [DataRow("http://0.0.0.0:8080", "http://127.0.0.1:8080")]
        [DataRow("http://[::]:8080", "http://127.0.0.1:8080")]
        [DataRow("http://localhost:5196", "http://localhost:5196")]
        [DataRow("http://10.0.0.5:5000", "http://10.0.0.5:5000")]
        [DataRow("http://[::1]:5000", "http://[::1]:5000")]
        public void Choose_PlainHttpAddress_IsDialledWithALoopbackForEveryInterface(string listeningOn, string expected)
        {
            Assert.AreEqual(expected, ServerSelfAddress.Choose(new[] { listeningOn }));
        }

        [TestMethod]
        public void Choose_SeveralAddresses_IsTheFirstPlainHttpOne()
        {
            Assert.AreEqual(
                "http://localhost:5196",
                ServerSelfAddress.Choose(new[] { "https://localhost:7196", "http://unix:/run/app.sock", "http://localhost:5196", "http://localhost:5197" }));
        }

        [TestMethod]
        [DataRow(null, "(none)")]
        [DataRow("https://+:7196", "https://+:7196")]
        [DataRow("http://unix:/run/app.sock", "http://unix:/run/app.sock")]
        [DataRow("not an address", "not an address")]
        [DataRow("http://127.0.0.1:0", "http://127.0.0.1:0")]
        public void Choose_NothingToDial_IsRefusedNamingTheAddresses(string? listeningOn, string named)
        {
            InvalidOperationException exception = Assert.ThrowsException<InvalidOperationException>(
                () => ServerSelfAddress.Choose(listeningOn == null ? Array.Empty<string>() : new[] { listeningOn }));

            StringAssert.EndsWith(exception.Message, $"can be dialled: {named}.");
        }

        [TestMethod]
        public async Task AddServerSelfAddress_ServerOnPlainHttp_KnowsItsAddress()
        {
            await using WebApplication app = Server("http://127.0.0.1:0", selfAddress: true);

            await app.StartAsync();

            Assert.AreEqual(app.Urls.Single(), app.Services.GetRequiredService<ServerSelfAddress>().Url);
        }

        [TestMethod]
        public async Task Url_AskedForBeforeTheServerStarted_IsNotKept()
        {
            await using WebApplication app = Server("http://localhost:5196", selfAddress: true, kestrel => kestrel.Listen(IPAddress.Loopback, 0));
            ServerSelfAddress address = app.Services.GetRequiredService<ServerSelfAddress>();
            Assert.ThrowsException<InvalidOperationException>(() => address.Url);
            app.Urls.Add("http://localhost:5196");
            Assert.AreEqual("http://localhost:5196", address.Url);

            // Kestrel listens where it is told to itself, whatever the configured address.
            await app.StartAsync();

            Assert.AreNotEqual("http://localhost:5196", address.Url);
            Assert.AreEqual(app.Urls.Single(), address.Url);
        }

        [TestMethod]
        public async Task StartAsync_NoPlainHttpListener_FailsOnlyForAServerThatAsksForItsAddress()
        {
            string socket = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.sock");
            await using WebApplication asking = Server($"http://unix:{socket}a", selfAddress: true);
            await using WebApplication other = Server($"http://unix:{socket}b", selfAddress: false);

            await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => asking.StartAsync());
            await other.StartAsync();
        }

        private static WebApplication Server(string url, bool selfAddress, Action<KestrelServerOptions>? configure = null)
        {
            WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
            builder.WebHost.UseUrls(url).ConfigureKestrel(options => configure?.Invoke(options));
            builder.Logging.ClearProviders();
            builder.Services.AddMcpServer()
                .WithHttpTransport(options => options.Stateless = true)
                .WithCommands(new CommandCatalog<string>(Array.Empty<CommandDefinition<string>>()), _ => "context", fileScheme: "sample");

            if (selfAddress)
            {
                builder.Services.AddServerSelfAddress();
            }

            return builder.Build();
        }
    }
}
