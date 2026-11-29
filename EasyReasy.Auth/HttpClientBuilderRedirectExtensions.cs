using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;

namespace EasyReasy.Auth
{
    /// <summary>
    /// Keeps a named <see cref="HttpClient"/> from following redirects, for a client that sends secrets (a code and client
    /// secret) or fetches what it then trusts (keys, metadata) and must get them from the address it checked.
    /// </summary>
    public static class HttpClientBuilderRedirectExtensions
    {
        /// <summary>
        /// Turns off <c>AllowAutoRedirect</c> on the client's primary handler, a <see cref="SocketsHttpHandler"/> or an
        /// <see cref="HttpClientHandler"/>, whichever the client is built with: the default, or one the application sets
        /// with <c>ConfigurePrimaryHttpMessageHandler</c>, before or after this call. It runs after every other
        /// configuration of the client, so a handler set later cannot turn redirects back on.
        /// </summary>
        /// <remarks>
        /// A primary handler of another type is the application's to keep from following redirects.
        /// </remarks>
        /// <param name="builder">The client's builder.</param>
        /// <returns>The builder, for chaining.</returns>
        public static IHttpClientBuilder FollowNoRedirects(this IHttpClientBuilder builder)
        {
            ArgumentNullException.ThrowIfNull(builder);

            builder.Services.PostConfigure<HttpClientFactoryOptions>(builder.Name, options =>
                options.HttpMessageHandlerBuilderActions.Add(handlerBuilder =>
                {
                    switch (handlerBuilder.PrimaryHandler)
                    {
                        case SocketsHttpHandler sockets:
                            sockets.AllowAutoRedirect = false;
                            break;
                        case HttpClientHandler client:
                            client.AllowAutoRedirect = false;
                            break;
                    }
                }));

            return builder;
        }
    }
}
