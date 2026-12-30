using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;

namespace EasyReasy.Commands.Mcp
{
    /// <summary>
    /// Where a server reaches its own API: the first plain-HTTP address it listens on. For a server whose tools call the API
    /// beside them, so that its authorization and validation hold for a tool call as for any other. Added by
    /// <see cref="ServiceCollectionExtensions.AddServerSelfAddress"/>.
    /// </summary>
    /// <remarks>
    /// Only plain HTTP, since a call to itself over HTTPS would need a certificate that names the loopback.
    /// </remarks>
    public sealed class ServerSelfAddress : IHostedLifecycleService
    {
        private const string Loopback = "127.0.0.1";

        // What a server listening on every interface calls its host; the loopback is one of them.
        private static readonly string[] EveryInterface = { "+", "*", "0.0.0.0", "[::]" };

        private readonly IServer _server;
        private string? _url;

        internal ServerSelfAddress(IServer server)
        {
            _server = server;
        }

        /// <summary>
        /// The address without a trailing slash, e.g. <c>http://127.0.0.1:5000</c>.
        /// </summary>
        /// <exception cref="InvalidOperationException">If the server is not listening yet, or not on plain HTTP.</exception>
        // The server takes requests a little before it reports having started, so it is worked out until then too, but kept only
        // from then on: before, the addresses may still be the configured ones rather than those it listens on.
        public string Url => _url ?? Current();

        private string Current()
        {
            return Choose(_server.Features.Get<IServerAddressesFeature>()?.Addresses ?? Array.Empty<string>());
        }

        internal static string Choose(IEnumerable<string> listeningOn)
        {
            return listeningOn.Select(Dialled).FirstOrDefault(address => address != null)
                ?? throw new InvalidOperationException(
                    "This server calls its own API over plain HTTP, but none of the addresses it listens on is an http one that can "
                    + $"be dialled: {string.Join(", ", listeningOn.DefaultIfEmpty("(none)"))}.");
        }

        /// <summary>
        /// The address to dial for one the server listens on, or null for one that is not plain HTTP over a network or whose
        /// port the server has yet to pick.
        /// </summary>
        private static string? Dialled(string listeningOn)
        {
            BindingAddress address;
            try
            {
                address = BindingAddress.Parse(listeningOn);
            }
            catch (FormatException)
            {
                return null;
            }

            if (!string.Equals(address.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) || address.IsUnixPipe || address.IsNamedPipe || address.Port == 0)
            {
                return null;
            }

            string host = EveryInterface.Contains(address.Host) ? Loopback : address.Host;
            return new UriBuilder(Uri.UriSchemeHttp, host, address.Port).Uri.GetLeftPart(UriPartial.Authority);
        }

        /// <summary>
        /// Finds the address once the server listens, so that a server without one fails to start rather than at its first call.
        /// </summary>
        Task IHostedLifecycleService.StartedAsync(CancellationToken cancellationToken)
        {
            _url = Current();
            return Task.CompletedTask;
        }

        Task IHostedLifecycleService.StartingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        Task IHostedService.StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        Task IHostedLifecycleService.StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        Task IHostedService.StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        Task IHostedLifecycleService.StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
