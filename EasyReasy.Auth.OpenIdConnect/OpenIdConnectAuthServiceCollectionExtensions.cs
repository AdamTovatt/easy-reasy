using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace EasyReasy.Auth.OpenIdConnect
{
    /// <summary>
    /// Extension methods for registering OpenID Connect sign-in services in the dependency injection container.
    /// </summary>
    public static class OpenIdConnectAuthServiceCollectionExtensions
    {
        /// <summary>
        /// The service key the application's <see cref="OpenIdConnectCodeFlow"/> is registered under, which only the
        /// <see cref="IOpenIdConnectAuthService"/> registration uses.
        /// </summary>
        private const string ApplicationFlowKey = "EasyReasy.Auth.OpenIdConnect:application";

        /// <summary>
        /// What resolving the service, or adding the endpoints, says when no resolver is registered.
        /// </summary>
        internal const string ResolverNotRegisteredMessage =
            $"{nameof(IOpenIdConnectProviderResolver)} is not registered in the DI container. Register your resolver, e.g.: " +
            $"builder.Services.AddScoped<{nameof(IOpenIdConnectProviderResolver)}, MyProviderResolver>();";

        /// <summary>
        /// Registers <see cref="IOpenIdConnectAuthService"/> (scoped) and what it needs. Register an
        /// <see cref="IOpenIdConnectProviderResolver"/> too, which supplies the providers, and an
        /// <see cref="ICompletedFlowStore"/>, which makes each flow complete once. To also serve the sign-in endpoints,
        /// register an <see cref="IOpenIdConnectAuthHandler"/> and call
        /// <see cref="OpenIdConnectAuthApplicationBuilderExtensions.AddOpenIdConnectAuthEndpoints"/>.
        /// </summary>
        /// <remarks>
        /// Registers <see cref="TimeProvider.System"/> as the clock unless one is registered already; state expiry, token
        /// lifetime and the max authentication age are all checked against the registered clock. Providers are called
        /// through the <see cref="OpenIdConnectCodeFlow.HttpClientName"/> client. Completed flows whose state has expired are
        /// deleted from the store every hour.
        /// </remarks>
        /// <param name="services">The service collection.</param>
        /// <param name="options">The state key and lifetime, and the forced authentication allowance.</param>
        /// <returns>The service collection for chaining.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
        /// <exception cref="ArgumentException">The options are invalid: a state key that is not 32 bytes, a state lifetime
        /// that is not positive, or a forced authentication allowance out of its range. Every problem is reported in one
        /// exception.</exception>
        public static IServiceCollection AddEasyReasyOpenIdConnectAuth(this IServiceCollection services, OpenIdConnectAuthOptions options)
        {
            ArgumentNullException.ThrowIfNull(services);
            ArgumentNullException.ThrowIfNull(options);

            ArgumentProblems.ThrowIfAny(options.FindProblems(), nameof(OpenIdConnectAuthOptions), nameof(options));

            // Copied now, as the options document; the flow is built when first resolved.
            OpenIdConnectAuthOptions copy = new OpenIdConnectAuthOptions
            {
                StateKey = options.StateKey.ToArray(),
                StateLifetime = options.StateLifetime,
                ForcedAuthenticationAllowance = options.ForcedAuthenticationAllowance,
            };

            services.AddOpenIdConnectCodeFlowDependencies();
            // Keyed, so it is the application's flow alone: a provider package builds its own under its own state key. The
            // application's providers may come from its own data, one per customer, so each is held to a redirect URI with
            // its own key.
            services.AddKeyedSingleton(ApplicationFlowKey, (serviceProvider, _) => new OpenIdConnectCodeFlow(
                copy,
                serviceProvider.GetRequiredService<IHttpClientFactory>(),
                serviceProvider.GetRequiredService<TimeProvider>(),
                requiresProviderKeySegment: true));
            services.AddScoped<IOpenIdConnectAuthService>(serviceProvider => new OpenIdConnectAuthService(
                serviceProvider.GetRequiredKeyedService<OpenIdConnectCodeFlow>(ApplicationFlowKey),
                serviceProvider.GetService<IOpenIdConnectProviderResolver>() ?? throw new InvalidOperationException(ResolverNotRegisteredMessage),
                serviceProvider.GetRequiredService<ICompletedFlowStore>()));

            return services;
        }

        /// <summary>
        /// Registers what every <see cref="OpenIdConnectCodeFlow"/> needs beside the application's own
        /// <see cref="ICompletedFlowStore"/>: <see cref="TimeProvider.System"/> as the clock unless one is registered, the
        /// provider client (<see cref="AddOpenIdConnectProviderHttpClient"/>), and the hourly sweep of the store. A
        /// provider package on the flow calls this when it registers; <see cref="AddEasyReasyOpenIdConnectAuth"/> does
        /// already. Several packages may call it: the store is still swept once an hour.
        /// </summary>
        /// <param name="services">The service collection.</param>
        /// <returns>The service collection for chaining.</returns>
        public static IServiceCollection AddOpenIdConnectCodeFlowDependencies(this IServiceCollection services)
        {
            ArgumentNullException.ThrowIfNull(services);

            services.TryAddSingleton(TimeProvider.System);
            services.AddOpenIdConnectProviderHttpClient();
            services.AddHostedService<CompletedFlowSweep>();

            return services;
        }

        /// <summary>
        /// Registers the <see cref="OpenIdConnectCodeFlow.HttpClientName"/> client the flow calls providers with, set not
        /// to follow redirects: a provider's discovery document, key set and token endpoint answer at the address the
        /// flow checked, and a code and client secret never follow a redirect to another.
        /// <see cref="AddOpenIdConnectCodeFlowDependencies"/> calls it, and so every package on the flow does.
        /// </summary>
        /// <remarks>
        /// Configure the returned builder for a proxy or a timeout; the timeout bounds each whole exchange, its body
        /// included. Redirects stay off on a <see cref="SocketsHttpHandler"/> or <see cref="HttpClientHandler"/> primary
        /// handler of the application's own, set before or after this call (see
        /// <see cref="HttpClientBuilderRedirectExtensions.FollowNoRedirects"/>); a handler of another type must not follow
        /// them. Private-address filtering, for an application whose providers' issuers come from its customers, belongs
        /// in such a handler (for example a <c>SocketsHttpHandler.ConnectCallback</c> refusing private addresses).
        /// </remarks>
        /// <param name="services">The service collection.</param>
        /// <returns>The client's builder.</returns>
        public static IHttpClientBuilder AddOpenIdConnectProviderHttpClient(this IServiceCollection services)
        {
            ArgumentNullException.ThrowIfNull(services);

            return services.AddHttpClient(OpenIdConnectCodeFlow.HttpClientName).FollowNoRedirects();
        }
    }
}
