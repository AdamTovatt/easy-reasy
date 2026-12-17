using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace EasyReasy.Auth
{
    /// <summary>
    /// Extension methods for configuring authentication and authorization for EasyReasy.
    /// </summary>
    public static class AuthServiceCollectionExtensions
    {
        /// <summary>
        /// Adds JWT authentication and authorization policies for EasyReasy.
        /// Uses default options: no issuer/audience validation, 30-second clock skew,
        /// and automatic registration of <see cref="IJwtTokenService"/>.
        /// </summary>
        /// <param name="services">The service collection to add authentication to.</param>
        /// <param name="jwtSecret">The secret key used to sign JWT tokens.</param>
        /// <returns>The service collection for chaining.</returns>
        public static IServiceCollection AddEasyReasyAuth(
            this IServiceCollection services,
            string jwtSecret)
        {
            return AddEasyReasyAuth(services, jwtSecret, configure: null);
        }

        /// <summary>
        /// Adds JWT authentication and authorization policies for EasyReasy
        /// with the specified configuration options.
        /// </summary>
        /// <param name="services">The service collection to add authentication to.</param>
        /// <param name="jwtSecret">The secret key used to sign JWT tokens.</param>
        /// <param name="configure">An optional action to configure <see cref="EasyReasyAuthOptions"/>.</param>
        /// <returns>The service collection for chaining.</returns>
        public static IServiceCollection AddEasyReasyAuth(
            this IServiceCollection services,
            string jwtSecret,
            Action<EasyReasyAuthOptions>? configure)
        {
            EasyReasyAuthOptions options = new EasyReasyAuthOptions();
            configure?.Invoke(options);
            options.Validate();

            JwtSigningSettings signing = new JwtSigningSettings(
                JwtTokenService.SigningKeyFromSecret(jwtSecret, nameof(jwtSecret)), options.Issuer, options.ClockSkew);
            services.AddSingleton(signing);

            // The one clock for issuing, refreshing and validating tokens. TryAdd, so a consumer's own registration
            // wins whether it comes before or after this call.
            services.TryAddSingleton(TimeProvider.System);

            services.AddAuthentication(authOptions =>
            {
                authOptions.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                authOptions.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
            })
            .AddJwtBearer();

            // The OAuth connection's scheme, registered here so an endpoint opened to connections runs with or without the
            // OAuth server; without it, the scheme refuses every token.
            OAuthConnectionBearer.AddTo(services);
            services.AddSingleton<IOAuthConnectionTokenCheck>(new OAuthConnectionTokenCheck(signing));

            // A plain Configure, like the rest of the parameters, so a consumer who replaces the parameters or the
            // lifetime validator in a later Configure keeps theirs.
            services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
                .Configure<TimeProvider>((bearerOptions, timeProvider) =>
                    bearerOptions.TokenValidationParameters = signing.CreateFirstPartyValidationParameters(options.Audience, timeProvider));

            // One instance, registered whether or not the option is on, so the reader below and the cookie helpers
            // share one prefix list and the helpers decide on/off by asking it IsEnabled.
            AccessTokenCookie accessTokenCookie = new AccessTokenCookie(options.CookieTokenPaths);
            services.AddSingleton(accessTokenCookie);

            // Likewise one instance whether or not the option is on, so the session writer and the helpers ask it
            // IsEnabled, and the start-up check compares the mapped endpoints with it.
            services.AddSingleton(new RefreshTokenCookie(options.RefreshTokenCookie));
            services.TryAddEnumerable(ServiceDescriptor.Transient<IStartupFilter, RefreshTokenCookieStartupCheck>());

            // In precedence order: an explicit token on the request beats the ambient cookie.
            List<IBearerTokenSource> tokenSources = new List<IBearerTokenSource>();

            if (options.QueryStringTokenPaths.Count > 0)
            {
                tokenSources.Add(new QueryStringTokenFallback(options.QueryStringTokenPaths));
            }

            if (accessTokenCookie.IsEnabled)
            {
                tokenSources.Add(accessTokenCookie);
            }

            if (tokenSources.Count > 0)
            {
                FallbackTokenBearerEvents.AddTo(services, tokenSources);
            }

            services.AddAuthorization(authzOptions =>
            {
                authzOptions.AddPolicy("ApiKeyOnly", policy =>
                    policy.RequireClaim(EasyReasyClaimTypes.AuthType, EasyReasyAuthTypes.ApiKey));
                authzOptions.AddPolicy("UserOnly", policy =>
                    policy.RequireClaim(EasyReasyClaimTypes.AuthType, EasyReasyAuthTypes.User));
            });

            // Register JWT token service for dependency injection if requested
            if (options.RegisterJwtTokenService)
            {
                services.AddSingleton<IJwtTokenService>(
                    provider => signing.CreateFirstPartyTokenService(options.Audience, provider.GetRequiredService<TimeProvider>()));
            }

            return services;
        }

        /// <summary>
        /// Registers the <see cref="IPasswordResetTokenHandler"/> for dependency injection as a singleton.
        /// </summary>
        /// <param name="services">The service collection to add the handler to.</param>
        /// <returns>The service collection for chaining.</returns>
        public static IServiceCollection AddPasswordResetTokenHandler(this IServiceCollection services)
        {
            services.AddSingleton<IPasswordResetTokenHandler, SecurePasswordResetTokenHandler>();
            return services;
        }

        /// <summary>
        /// Registers the refresh token service and its backing store for dependency injection.
        /// The consumer-provided <typeparamref name="TStore"/> is registered as scoped.
        /// </summary>
        /// <remarks>
        /// If an <see cref="IAuthAuditLogger"/> is registered in the same service collection,
        /// the refresh token service picks it up automatically and invokes its hooks on every
        /// refresh, logout, and bulk session invalidation. If an <see cref="IRefreshClaimsResolver"/>
        /// is registered, the refresh token service picks it up automatically and invokes it on
        /// every refresh to either re-evaluate the claims and roles that ride onto the new
        /// tokens or deny the refresh outright. Both registrations are optional and must be
        /// added to the service collection before this method is called.
        /// </remarks>
        /// <typeparam name="TStore">
        /// The consumer's implementation of <see cref="IRefreshTokenStore"/> for persisting refresh tokens.
        /// </typeparam>
        /// <param name="services">The service collection to add the refresh token service to.</param>
        /// <param name="refreshTokenLifetime">
        /// The lifetime of refresh tokens. Defaults to 30 days if not specified.
        /// </param>
        /// <param name="accessTokenLifetime">
        /// The lifetime of the access tokens this service issues, a session's first (<see cref="IRefreshTokenService.StartSessionAsync"/>) and every refreshed one. Defaults to 1 hour if not specified.
        /// </param>
        /// <param name="concurrentSessionPolicy">
        /// How many concurrent sessions a single subject may hold. Defaults to
        /// <see cref="ConcurrentSessionPolicy.AllowMultiple"/> (no limit).
        /// <see cref="ConcurrentSessionPolicy.SingleSession"/> revokes a subject's existing sessions
        /// each time a new one is created. See <see cref="ConcurrentSessionPolicy"/>.
        /// </param>
        /// <returns>The service collection for chaining.</returns>
        public static IServiceCollection AddRefreshTokenService<TStore>(
            this IServiceCollection services,
            TimeSpan? refreshTokenLifetime = null,
            TimeSpan? accessTokenLifetime = null,
            ConcurrentSessionPolicy concurrentSessionPolicy = ConcurrentSessionPolicy.AllowMultiple)
            where TStore : class, IRefreshTokenStore
        {
            services.TryAddSingleton(TimeProvider.System);
            services.AddScoped<IRefreshTokenStore, TStore>();
            services.AddScoped<IRefreshTokenService>(provider =>
            {
                IRefreshTokenStore store = provider.GetRequiredService<IRefreshTokenStore>();
                IAuthAuditLogger? auditLogger = provider.GetService<IAuthAuditLogger>();
                IRefreshClaimsResolver? claimsResolver = provider.GetService<IRefreshClaimsResolver>();
                TimeProvider timeProvider = provider.GetRequiredService<TimeProvider>();
                return new RefreshTokenService(store, refreshTokenLifetime, accessTokenLifetime, auditLogger, claimsResolver, concurrentSessionPolicy, timeProvider);
            });

            return services;
        }
    }
}
