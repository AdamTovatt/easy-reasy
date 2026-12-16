using Microsoft.Extensions.DependencyInjection;

namespace EasyReasy.Auth.Testing
{
    /// <summary>
    /// Extension methods for a test host of an app that registers the OAuth authorization server.
    /// </summary>
    public static class OAuthTestServiceCollectionExtensions
    {
        /// <summary>
        /// Answers the server's client ID metadata document fetches from <paramref name="documents"/> instead of the
        /// network, by making it the primary handler of
        /// <see cref="OAuthServerServiceCollectionExtensions.MetadataDocumentHttpClientName"/>. Call it in the test host
        /// after the app's own registrations.
        /// </summary>
        /// <param name="services">The test host's service collection.</param>
        /// <param name="documents">The documents to serve.</param>
        /// <returns>The service collection for chaining.</returns>
        public static IServiceCollection AddOAuthTestMetadataDocuments(this IServiceCollection services, OAuthTestMetadataDocuments documents)
        {
            ArgumentNullException.ThrowIfNull(services);
            ArgumentNullException.ThrowIfNull(documents);

            services.AddHttpClient(OAuthServerServiceCollectionExtensions.MetadataDocumentHttpClientName)
                .ConfigurePrimaryHttpMessageHandler(() => documents);
            return services;
        }
    }
}
