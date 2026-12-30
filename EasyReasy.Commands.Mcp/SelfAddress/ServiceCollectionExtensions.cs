using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.Extensions.DependencyInjection;

namespace EasyReasy.Commands.Mcp
{
    /// <summary>
    /// Registers what a server's tools may need besides the tools themselves.
    /// </summary>
    public static class ServiceCollectionExtensions
    {
        /// <summary>
        /// Adds <see cref="ServerSelfAddress"/>, for tools that call this server's own API. A server that adds it fails to start
        /// unless it listens on plain HTTP; one that does not is not held to that.
        /// </summary>
        /// <param name="services">The services.</param>
        /// <returns><paramref name="services"/>.</returns>
        public static IServiceCollection AddServerSelfAddress(this IServiceCollection services)
        {
            return services
                .AddSingleton(provider => new ServerSelfAddress(provider.GetRequiredService<IServer>()))
                .AddHostedService(provider => provider.GetRequiredService<ServerSelfAddress>());
        }
    }
}
