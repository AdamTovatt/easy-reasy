using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Client;

namespace EasyReasy.Commands.Mcp.Tests
{
    /// <summary>
    /// A server of a catalog's tools on a free loopback port, with a client of it.
    /// </summary>
    internal sealed class McpHost : IAsyncDisposable
    {
        private readonly WebApplication _app;

        private McpHost(WebApplication app, McpClient client, RecordingLoggerProvider logs)
        {
            _app = app;
            Client = client;
            Logs = logs;
        }

        public McpClient Client { get; }

        public RecordingLoggerProvider Logs { get; }

        public static async Task<McpHost> StartAsync<TContext>(
            CommandCatalog<TContext> catalog, Func<McpToolCall, TContext> createContext, Action<HttpContext>? onRequest = null, Action<IServiceCollection>? addServices = null)
        {
            RecordingLoggerProvider logs = new RecordingLoggerProvider();
            WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders().AddProvider(logs);
            addServices?.Invoke(builder.Services);
            builder.Services.AddMcpServer()
                .WithHttpTransport(options => options.Stateless = true)
                .WithCommands(catalog, createContext, fileScheme: "sample");

            WebApplication app = builder.Build();
            app.Use((context, next) =>
            {
                onRequest?.Invoke(context);
                return next(context);
            });
            app.MapMcp("/mcp");
            await app.StartAsync();

            McpClient client = await McpClient.CreateAsync(
                new HttpClientTransport(new HttpClientTransportOptions { Endpoint = new Uri($"{app.Urls.Single()}/mcp") }));
            return new McpHost(app, client, logs);
        }

        public async ValueTask DisposeAsync()
        {
            await Client.DisposeAsync();
            await _app.DisposeAsync();
        }
    }
}
