using Microsoft.Extensions.DependencyInjection;

namespace EasyReasy.Auth.Tests
{
    /// <summary>
    /// Reads a named client's primary handler as the factory builds it, for tests of how a package registers its client.
    /// Linked into the OpenID Connect and Microsoft test projects.
    /// </summary>
    internal static class PrimaryHttpHandler
    {
        /// <summary>
        /// The innermost handler of a named client, under the factory's own delegating handlers.
        /// </summary>
        public static HttpMessageHandler Of(IServiceProvider provider, string clientName)
        {
            HttpMessageHandler handler = provider.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(clientName);
            while (handler is DelegatingHandler delegating && delegating.InnerHandler != null)
            {
                handler = delegating.InnerHandler;
            }

            return handler;
        }

        /// <summary>
        /// Whether a named client's primary handler follows redirects.
        /// </summary>
        public static bool AllowsAutoRedirect(IServiceProvider provider, string clientName)
        {
            HttpMessageHandler handler = Of(provider, clientName);
            return handler switch
            {
                SocketsHttpHandler sockets => sockets.AllowAutoRedirect,
                HttpClientHandler client => client.AllowAutoRedirect,
                _ => throw new AssertFailedException($"Unexpected primary handler {handler.GetType().Name}."),
            };
        }
    }
}
