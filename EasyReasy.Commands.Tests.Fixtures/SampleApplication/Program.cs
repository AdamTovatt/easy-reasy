using EasyReasy.Commands;
using EasyReasy.Commands.Mcp;

namespace SampleApplication
{
    /// <summary>
    /// <c>serve</c> serves the command as an MCP tool, on a free port it prints; anything else is the command line.
    /// </summary>
    internal static class Program
    {
        private static readonly CommandCatalog<Greeter> Catalog = new CommandCatalog<Greeter>(new[] { GreetCommand.Definition });

        public static async Task<int> Main(string[] args)
        {
            if (args is ["serve"])
            {
                await ServeAsync();
                return 0;
            }

            CommandLineHost<Greeter> host = new CommandLineHost<Greeter>(
                Catalog, new CommandLineOptions { Executable = "sample", About = "Greets people." });

            return await host.RunAsync(args, () => new Greeter(), Console.Out, Console.Error, CancellationToken.None);
        }

        private static async Task ServeAsync()
        {
            WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();
            builder.Services.AddSingleton<Greeter>();
            builder.Services.AddMcpServer()
                .WithHttpTransport(options => options.Stateless = true)
                .WithCommands(Catalog, call => call.Services.GetRequiredService<Greeter>(), fileScheme: "sample");

            await using WebApplication app = builder.Build();
            app.MapMcp("/mcp");
            await app.StartAsync();

            Console.WriteLine(app.Urls.Single());
            await app.WaitForShutdownAsync();
        }
    }
}
