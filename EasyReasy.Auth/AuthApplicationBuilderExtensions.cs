using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace EasyReasy.Auth
{
    /// <summary>
    /// Extension methods for configuring the EasyReasy authentication middleware pipeline.
    /// </summary>
    public static class AuthApplicationBuilderExtensions
    {

        /// <summary>
        /// Builds the <c>errors</c> messages for one field that a credential-less request left unset.
        /// </summary>
        /// <param name="fieldName">The wire (JSON) name of the field, as the caller spells it.</param>
        /// <returns>The messages to report under that field.</returns>
        private static string[] RequiredFieldMessages(string fieldName)
        {
            return new string[] { $"The {fieldName} field is required." };
        }

        /// <summary>
        /// Collects the wire names of the credential fields a login request left unset, keyed for the
        /// <c>errors</c> object of a validation problem. Empty when the request carries both credentials.
        /// </summary>
        /// <param name="request">The bound login request.</param>
        /// <returns>One entry per missing field, keyed by the wire (JSON) field name.</returns>
        private static Dictionary<string, string[]> CollectMissingLoginFields(LoginAuthRequest request)
        {
            Dictionary<string, string[]> missingFields = new Dictionary<string, string[]>();

            if (string.IsNullOrEmpty(request.Username))
            {
                missingFields[LoginAuthRequest.UsernameFieldName] = RequiredFieldMessages(LoginAuthRequest.UsernameFieldName);
            }

            if (string.IsNullOrEmpty(request.Password))
            {
                missingFields[LoginAuthRequest.PasswordFieldName] = RequiredFieldMessages(LoginAuthRequest.PasswordFieldName);
            }

            return missingFields;
        }

        /// <summary>
        /// Collects the wire names of the credential fields an API key request left unset, keyed for the
        /// <c>errors</c> object of a validation problem. Empty when the request carries a key.
        /// </summary>
        /// <param name="request">The bound API key request.</param>
        /// <returns>One entry per missing field, keyed by the wire (JSON) field name.</returns>
        private static Dictionary<string, string[]> CollectMissingApiKeyFields(ApiKeyAuthRequest request)
        {
            Dictionary<string, string[]> missingFields = new Dictionary<string, string[]>();

            if (string.IsNullOrEmpty(request.ApiKey))
            {
                missingFields[ApiKeyAuthRequest.ApiKeyFieldName] = RequiredFieldMessages(ApiKeyAuthRequest.ApiKeyFieldName);
            }

            return missingFields;
        }

        /// <summary>
        /// Returns the value unless it is null or empty, in which case <c>null</c>, so that an audit row
        /// either names an identifier the caller supplied or names none.
        /// </summary>
        /// <param name="value">The value to normalise.</param>
        /// <returns>The value, or <c>null</c> when it is null or empty.</returns>
        private static string? NullIfEmpty(string? value)
        {
            return string.IsNullOrEmpty(value) ? null : value;
        }

        /// <summary>
        /// Resolves <see cref="IAuthAuditLogger"/> from the request scope (if registered) and invokes the supplied hook.
        /// No-op when no logger is registered. Used by the endpoint-driven hooks (<see cref="IAuthAuditLogger.OnLoginAsync"/>
        /// and <see cref="IAuthAuditLogger.OnApiKeyAuthAsync"/>); the service-driven hooks (<c>OnRefreshAsync</c>,
        /// <c>OnLogoutAsync</c>, <c>OnSessionsInvalidatedAsync</c>) are invoked from inside <see cref="RefreshTokenService"/>.
        /// </summary>
        private static async Task InvokeAuditHookAsync(HttpContext httpContext, Func<IAuthAuditLogger, HttpContext, Task> hook)
        {
            IAuthAuditLogger? auditLogger = httpContext.RequestServices.GetService<IAuthAuditLogger>();
            if (auditLogger != null)
            {
                await hook(auditLogger, httpContext);
            }
        }

        /// <summary>
        /// Adds authentication, authorization, claims injection, and progressive delay middleware
        /// to the application pipeline using default options.
        /// </summary>
        /// <param name="app">The application builder.</param>
        /// <returns>The application builder for chaining.</returns>
        public static IApplicationBuilder UseEasyReasyAuth(this IApplicationBuilder app)
        {
            return UseEasyReasyAuth(app, configure: null);
        }

        /// <summary>
        /// Adds authentication, authorization, claims injection, and (optionally) progressive delay middleware
        /// to the application pipeline with the specified configuration.
        /// </summary>
        /// <param name="app">The application builder.</param>
        /// <param name="configure">An optional action to configure <see cref="ProgressiveDelayOptions"/>.</param>
        /// <returns>The application builder for chaining.</returns>
        public static IApplicationBuilder UseEasyReasyAuth(
            this IApplicationBuilder app,
            Action<ProgressiveDelayOptions>? configure)
        {
            ProgressiveDelayOptions options = new ProgressiveDelayOptions();
            configure?.Invoke(options);

            app.UseAuthentication();
            app.UseAuthorization();
            app.UseMiddleware<ClaimsInjectionMiddleware>();

            if (options.Enabled)
            {
                app.UseMiddleware<ProgressiveDelayMiddleware>(options);
            }

            return app;
        }

        /// <summary>
        /// Adds an API key authentication endpoint to the application.
        /// </summary>
        /// <remarks>
        /// Requires <see cref="IAuthRequestValidationService"/> to be registered in DI.
        /// If <see cref="IAuthAuditLogger"/> is registered, <see cref="IAuthAuditLogger.OnApiKeyAuthAsync"/>
        /// is invoked after validation (for both success and failure) before the response is written.
        /// An exception thrown by the audit logger will propagate out of the endpoint as a 500.
        /// <para>
        /// A request whose <c>apiKey</c> is absent or empty never becomes an authentication attempt:
        /// the validation service is not called and the response is a <c>400 Bad Request</c> validation problem
        /// keyed by the wire field name, not a <c>401 Unauthorized</c>. The audit hook still fires exactly once,
        /// with <see cref="ApiKeyAuthFailureReason.MissingKey"/>.
        /// </para>
        /// <para>
        /// This endpoint serves programs, not browsers, so it never sets the access-token cookie, even when
        /// <see cref="EasyReasyAuthOptions.CookieTokenPaths"/> is non-empty.
        /// </para>
        /// </remarks>
        /// <param name="app">The web application.</param>
        /// <returns>The web application for chaining.</returns>
        public static WebApplication AddApiAuthEndpoint(this WebApplication app)
        {
            LibraryRouteMetadata.MapGroup(app).MapPost("/api/auth/apikey", async (ApiKeyAuthRequest request, IAuthRequestValidationService validationService, IJwtTokenService jwtTokenService, HttpContext httpContext) =>
            {
                httpContext.SetNoStoreCacheControl();

                Dictionary<string, string[]> missingFields = CollectMissingApiKeyFields(request);

                if (missingFields.Count > 0)
                {
                    ApiKeyAuthResult missingKeyResult = ApiKeyAuthResult.Failed(
                        ApiKeyAuthFailureReason.MissingKey,
                        attemptedClientId: NullIfEmpty(request.ClientId));

                    await InvokeAuditHookAsync(httpContext, (logger, ctx) => logger.OnApiKeyAuthAsync(ctx, missingKeyResult));

                    return Results.ValidationProblem(missingFields);
                }

                ApiKeyAuthResult result = await validationService.ValidateApiKeyRequestAsync(request, jwtTokenService, httpContext);

                await InvokeAuditHookAsync(httpContext, (logger, ctx) => logger.OnApiKeyAuthAsync(ctx, result));

                if (result.Success && result.AuthResponse != null)
                {
                    httpContext.MarkAuthenticationSucceeded();
                    return Results.Ok(result.AuthResponse);
                }

                return Results.Unauthorized();
            })
                .AllowAnonymous()
                .Produces<AuthResponse>(StatusCodes.Status200OK)
                .ProducesValidationProblem(StatusCodes.Status400BadRequest)
                .Produces(StatusCodes.Status401Unauthorized);

            return app;
        }

        /// <summary>
        /// Adds a username/password authentication endpoint to the application.
        /// </summary>
        /// <remarks>
        /// Requires <see cref="IAuthRequestValidationService"/> to be registered in DI.
        /// If <see cref="IAuthAuditLogger"/> is registered, <see cref="IAuthAuditLogger.OnLoginAsync"/>
        /// is invoked after validation (for both success and failure) before the response is written.
        /// An exception thrown by the audit logger will propagate out of the endpoint as a 500.
        /// <para>
        /// A request whose <c>username</c> or <c>password</c> is absent or empty never becomes an authentication
        /// attempt: the validation service is not called and the response is a <c>400 Bad Request</c> validation
        /// problem with one entry per missing field, keyed by the wire field name rather than the CLR property name,
        /// not a <c>401 Unauthorized</c>. The audit hook still fires exactly once, with
        /// <see cref="LoginFailureReason.MissingCredentials"/> and the attempted subject where the request supplied one.
        /// A whitespace-only value is a value the caller supplied, so it goes on to the validation service and takes
        /// the ordinary 401.
        /// </para>
        /// <para>
        /// When <see cref="EasyReasyAuthOptions.CookieTokenPaths"/> is non-empty, a successful login also sets the
        /// access-token cookie through <see cref="HttpContextExtensions.TrySetAccessTokenCookie"/>, so a token too large
        /// for the cookie is logged and the sign-in still succeeds. The JSON response is unchanged.
        /// </para>
        /// </remarks>
        /// <param name="app">The web application.</param>
        /// <returns>The web application for chaining.</returns>
        public static WebApplication AddLoginAuthEndpoint(this WebApplication app)
        {
            // A lambda rather than the method group, so the endpoint keeps its display name, which request logs carry.
            LibraryRouteMetadata.MapGroup(app).MapPost("/api/auth/login", async (LoginAuthRequest request, IAuthRequestValidationService validationService, IJwtTokenService jwtTokenService, HttpContext httpContext) =>
                await HandleLoginAsync(request, validationService, jwtTokenService, httpContext))
                .AllowAnonymous()
                .Produces<AuthResponse>(StatusCodes.Status200OK)
                .ProducesValidationProblem(StatusCodes.Status400BadRequest)
                .Produces(StatusCodes.Status401Unauthorized);

            return app;
        }

        /// <summary>
        /// The username/password sign-in, shared by the body route and the refresh-token cookie route, which differ
        /// only in the transport their endpoint was mapped with.
        /// </summary>
        private static async Task<IResult> HandleLoginAsync(LoginAuthRequest request, IAuthRequestValidationService validationService, IJwtTokenService jwtTokenService, HttpContext httpContext)
        {
            httpContext.SetNoStoreCacheControl();

            Dictionary<string, string[]> missingFields = CollectMissingLoginFields(request);

            if (missingFields.Count > 0)
            {
                LoginResult missingCredentialsResult = LoginResult.Failed(
                    LoginFailureReason.MissingCredentials,
                    attemptedSubject: NullIfEmpty(request.Username));

                await InvokeAuditHookAsync(httpContext, (logger, ctx) => logger.OnLoginAsync(ctx, missingCredentialsResult));

                return Results.ValidationProblem(missingFields);
            }

            LoginResult result = await validationService.ValidateLoginRequestAsync(request, jwtTokenService, httpContext);

            await InvokeAuditHookAsync(httpContext, (logger, ctx) => logger.OnLoginAsync(ctx, result));

            if (result.Success && result.AuthResponse != null)
            {
                // The validation service hands over only the AuthResponse, so a cookie route reads the refresh
                // token's expiry from the store.
                return await SessionResponseWriter.CompleteAsync(httpContext, result.AuthResponse, refreshTokenExpiresAt: null);
            }

            return Results.Unauthorized();
        }

        /// <summary>
        /// Adds a refresh token endpoint to the application.
        /// Requires <see cref="IRefreshTokenService"/> and <see cref="IJwtTokenService"/> to be registered in DI.
        /// If <see cref="IAuthAuditLogger"/> is registered, its <see cref="IAuthAuditLogger.OnRefreshAsync"/>
        /// hook is invoked by <see cref="IRefreshTokenService.RefreshAsync"/> after the refresh attempt
        /// (for both success and failure) before the response is written.
        /// An exception thrown by the audit logger will propagate out of the endpoint as a 500.
        /// </summary>
        /// <remarks>
        /// When <see cref="EasyReasyAuthOptions.CookieTokenPaths"/> is non-empty, a successful refresh replaces the
        /// access-token cookie and a failed one clears it. The JSON response is unchanged.
        /// <para>
        /// A refused refresh is answered by <see cref="RefreshResult.ToRefusalHttpResult"/>.
        /// </para>
        /// </remarks>
        /// <param name="app">The web application.</param>
        /// <returns>The web application for chaining.</returns>
        public static WebApplication AddRefreshEndpoint(this WebApplication app)
        {
            LibraryRouteMetadata.MapGroup(app).MapPost("/api/auth/refresh", async (RefreshRequest request, IRefreshTokenService refreshTokenService, IJwtTokenService jwtTokenService, HttpContext httpContext) =>
            {
                httpContext.SetNoStoreCacheControl();
                RefreshResult result = await refreshTokenService.RefreshAsync(request.RefreshToken, jwtTokenService, httpContext, httpContext.RequestAborted);

                if (result.Success)
                {
                    // The old refresh token is already used up, so failing here would lose the new one: a token
                    // too large for the access-token cookie is logged and the refresh still succeeds.
                    return await SessionResponseWriter.CompleteAsync(httpContext, result.AuthResponse, result.RefreshTokenExpiresAt);
                }

                // A refused refresh ends this browser's session, so its cookie goes with it rather than outliving
                // the session until the access token's exp.
                if (httpContext.IsAccessTokenCookieEnabled())
                {
                    httpContext.ClearAccessTokenCookie();
                }

                return result.ToRefusalHttpResult();
            }).AllowAnonymous()
                .Produces<AuthResponse>(StatusCodes.Status200OK)
                .ProducesValidationProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status401Unauthorized); // bare, or with the resolver's reason

            return app;
        }

        /// <summary>
        /// Adds a logout endpoint that revokes the refresh token family for the supplied token.
        /// Requires <see cref="IRefreshTokenService"/> to be registered in DI.
        /// </summary>
        /// <remarks>
        /// The endpoint is anonymous (no access token required), accepts a <see cref="LogoutRequest"/> body,
        /// and always returns 204 No Content — even when the token is unknown, null, or already invalidated —
        /// so that the response body does not reveal whether the supplied token was known.
        /// If <see cref="IAuthAuditLogger"/> is registered, its <see cref="IAuthAuditLogger.OnLogoutAsync"/>
        /// hook is invoked by <see cref="IRefreshTokenService.LogoutAsync"/> before the response is written,
        /// so consumers can record which family was invalidated even though the wire response carries no body.
        /// An exception thrown by the audit logger will propagate out of the endpoint as a 500.
        /// <para>
        /// When <see cref="EasyReasyAuthOptions.CookieTokenPaths"/> is non-empty, every 204 clears the access-token
        /// cookie, whether or not the token was known.
        /// </para>
        /// </remarks>
        /// <param name="app">The web application.</param>
        /// <returns>The web application for chaining.</returns>
        public static WebApplication AddLogoutEndpoint(this WebApplication app)
        {
            LibraryRouteMetadata.MapGroup(app).MapPost("/api/auth/logout", async (LogoutRequest request, IRefreshTokenService refreshTokenService, HttpContext httpContext) =>
            {
                httpContext.SetNoStoreCacheControl();
                await refreshTokenService.LogoutAsync(request.RefreshToken, httpContext, httpContext.RequestAborted);

                // On every 204, known token or not, so the response still does not reveal which it was.
                if (httpContext.IsAccessTokenCookieEnabled())
                {
                    httpContext.ClearAccessTokenCookie();
                }

                return Results.NoContent();
            }).AllowAnonymous();

            return app;
        }

        /// <summary>
        /// Adds a browser session's sign-in, refresh and sign-out under <see cref="RefreshTokenCookieOptions.Path"/>,
        /// keeping the refresh token in the <c>__Secure-refresh_token</c> cookie, which no script can read, instead of
        /// the response body.
        /// </summary>
        /// <remarks>
        /// Maps beside the body routes of <see cref="AddAuthEndpoints"/>, which return the refresh token in the body
        /// for native clients:
        /// <list type="bullet">
        /// <item><description><c>POST {Path}/login</c> takes the same request, audit hook and validation service as
        /// <see cref="AddLoginAuthEndpoint"/>, writes the cookie and answers with a <see cref="BrowserSessionResponse"/>,
        /// the access token without the refresh token.</description></item>
        /// <item><description><c>POST {Path}/refresh</c> takes no body: it rotates the token in the cookie through
        /// <see cref="IRefreshTokenService.RefreshAsync"/>, rewrites the cookie and answers with a
        /// <see cref="BrowserSessionResponse"/>; it answers each refusal as <see cref="BrowserSessionRefreshStatus"/>
        /// describes: 403, 400 without the cookie, or 401 through
        /// <see cref="RefreshResult.ToRefusalHttpResult"/>.</description></item>
        /// <item><description><c>POST {Path}/logout</c> takes no body: it revokes the cookie's family through
        /// <see cref="IRefreshTokenService.LogoutAsync"/>, expires the cookie and always answers 204.</description></item>
        /// </list>
        /// All three honour only a <c>POST</c> whose <c>Origin</c> is one of
        /// <see cref="RefreshTokenCookieOptions.AllowedOrigins"/>; another request gets a 403 (sign-in and refresh) or
        /// 204 (sign-out), changes nothing and fires no audit hook. The sign-in refuses it before checking the
        /// credentials, since a cookie set for another page could never be read back. A refresh without the cookie, or
        /// refused by the service, expires the cookie. When <see cref="EasyReasyAuthOptions.CookieTokenPaths"/> is
        /// non-empty, the access-token cookie is set and cleared alongside, as on the body routes. The cookie's token
        /// rotates and is checked for reuse like any refresh token, so tabs sharing the cookie should refresh one at a
        /// time: a request sent with the old cookie that arrives once the new one has been used ends the session.
        /// </remarks>
        /// <param name="app">The web application.</param>
        /// <param name="allowUsernamePassword">Whether to map the username/password sign-in. Default is true. Without
        /// it, sessions start from a provider sign-in marked with
        /// <see cref="RefreshTokenCookieEndpointConventionBuilderExtensions.WithRefreshTokenCookie"/>, or from an endpoint
        /// of your own through <see cref="RefreshTokenCookieHttpContextExtensions.SetRefreshTokenCookieAsync(HttpContext, SessionStartResult)"/>.</param>
        /// <returns>The endpoints, one builder each.</returns>
        /// <exception cref="InvalidOperationException">
        /// Thrown when <see cref="EasyReasyAuthOptions.RefreshTokenCookie"/> is not set, or when
        /// <see cref="IRefreshTokenService"/> or (with the sign-in) <see cref="IAuthRequestValidationService"/> is not
        /// registered; every problem is named in the one exception. Without an <see cref="IRefreshTokenStore"/> the
        /// application fails when it starts, as for every endpoint that keeps the refresh token in the cookie.
        /// </exception>
        public static RefreshTokenCookieEndpoints AddRefreshTokenCookieEndpoints(this WebApplication app, bool allowUsernamePassword = true)
        {
            // Without AddEasyReasyAuth nothing is registered, which reports as the option being off.
            RefreshTokenCookie cookie = app.Services.GetService<RefreshTokenCookie>() ?? new RefreshTokenCookie(options: null);
            IServiceProviderIsService serviceCheck = app.Services.GetRequiredService<IServiceProviderIsService>();
            List<string> errors = new List<string>();

            if (cookie.Path is not PathString path)
            {
                errors.Add($"{nameof(AddRefreshTokenCookieEndpoints)} needs the refresh-token cookie, but {RefreshTokenCookie.OptionNotSetProblem}");
                path = PathString.Empty;
            }

            // The store, which every cookie-marked endpoint needs, is checked once for all of them at startup.
            if (!serviceCheck.IsService(typeof(IRefreshTokenService)))
            {
                errors.Add(
                    $"{nameof(AddRefreshTokenCookieEndpoints)} needs {nameof(IRefreshTokenService)}, but it is not registered. " +
                    RefreshTokenCookie.RegisterRefreshTokenServiceAdvice);
            }

            if (allowUsernamePassword && !serviceCheck.IsService(typeof(IAuthRequestValidationService)))
            {
                errors.Add(
                    $"{nameof(IAuthRequestValidationService)} is not registered in the DI container, but the username/password sign-in is enabled. " +
                    $"Register it, e.g.: builder.Services.AddScoped<{nameof(IAuthRequestValidationService)}, MyAuthService>(); or pass allowUsernamePassword: false.");
            }

            if (errors.Count > 0)
            {
                throw new InvalidOperationException(string.Join("\n", errors));
            }

            // One group under the cookie's path, so the routes sit under it and carry the library's tag and the
            // cookie's own. Only the sign-in starts a session, so only it is marked for the cookie and gated: the
            // refresh and sign-out read the cookie under the same rule and answer a refused request themselves.
            RouteGroupBuilder session = LibraryRouteMetadata.MapGroup(app, path.Value ?? "")
                .AllowAnonymous()
                .WithMetadata(RefreshTokenCookieOwnRouteMetadata.Instance);

            // A lambda for the display name, as on the body login.
            RouteHandlerBuilder? login = allowUsernamePassword
                ? session.MapPost("/login", async (LoginAuthRequest request, IAuthRequestValidationService validationService, IJwtTokenService jwtTokenService, HttpContext httpContext) =>
                    await HandleLoginAsync(request, validationService, jwtTokenService, httpContext))
                    .WithRefreshTokenCookie()
                    .Produces<BrowserSessionResponse>(StatusCodes.Status200OK)
                    .ProducesValidationProblem(StatusCodes.Status400BadRequest)
                    .Produces(StatusCodes.Status401Unauthorized)
                    .Produces(StatusCodes.Status403Forbidden)
                : null;

            RouteHandlerBuilder refresh = session.MapPost("/refresh", async (IJwtTokenService jwtTokenService, HttpContext httpContext) =>
            {
                httpContext.SetNoStoreCacheControl();
                BrowserSessionRefreshResult result = await SessionResponseWriter.RefreshFromCookieAsync(httpContext, cookie, jwtTokenService);
                return result.ToHttpResult();
            })
                .Produces<BrowserSessionResponse>(StatusCodes.Status200OK)
                .Produces(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status401Unauthorized) // bare, or with the resolver's reason
                .Produces(StatusCodes.Status403Forbidden);

            RouteHandlerBuilder logout = session.MapPost("/logout", async (HttpContext httpContext) =>
            {
                httpContext.SetNoStoreCacheControl();
                await SessionResponseWriter.LogoutFromCookieAsync(httpContext, cookie);
                return Results.NoContent();
            })
                .Produces(StatusCodes.Status204NoContent);

            return new RefreshTokenCookieEndpoints
            {
                Login = login,
                Refresh = refresh,
                Logout = logout,
            };
        }

        /// <summary>
        /// Adds authentication endpoints to the application based on the specified options.
        /// </summary>
        /// <remarks>
        /// Requires <see cref="IAuthRequestValidationService"/> to be registered in DI.
        /// </remarks>
        /// <param name="app">The web application.</param>
        /// <param name="allowApiKeys">Whether to enable API key authentication. Default is true.</param>
        /// <param name="allowUsernamePassword">Whether to enable username/password authentication. Default is true.</param>
        /// <param name="allowRefresh">Whether to enable the refresh token endpoint. Default is false (opt-in because refresh changes how access tokens are issued).</param>
        /// <param name="allowLogout">Whether to enable the logout endpoint. Default is true (safe to expose because logout is a no-op for unknown tokens and gives consumers the full logout story out of the box).</param>
        /// <returns>The web application for chaining.</returns>
        public static WebApplication AddAuthEndpoints(
            this WebApplication app,
            bool allowApiKeys = true,
            bool allowUsernamePassword = true,
            bool allowRefresh = false,
            bool allowLogout = true)
        {
            // Fail fast at startup if the required services are not registered
            using (IServiceScope scope = app.Services.CreateScope())
            {
                if (allowApiKeys || allowUsernamePassword)
                {
                    IAuthRequestValidationService? validationService = scope.ServiceProvider.GetService<IAuthRequestValidationService>();
                    if (validationService == null)
                    {
                        throw new InvalidOperationException(
                            $"{nameof(IAuthRequestValidationService)} is not registered in the DI container, " +
                            $"but API key or username/password authentication is enabled. " +
                            $"Register it before calling {nameof(AddAuthEndpoints)}, e.g.: " +
                            $"builder.Services.AddScoped<{nameof(IAuthRequestValidationService)}, MyAuthService>(); " +
                            $"or disable with allowApiKeys: false and allowUsernamePassword: false.");
                    }
                }

                if (allowRefresh || allowLogout)
                {
                    IRefreshTokenService? refreshTokenService = scope.ServiceProvider.GetService<IRefreshTokenService>();
                    if (refreshTokenService == null)
                    {
                        throw new InvalidOperationException(
                            $"{nameof(IRefreshTokenService)} is not registered in the DI container, " +
                            $"but the refresh or logout endpoint is enabled. " +
                            $"Register it before calling {nameof(AddAuthEndpoints)}, e.g.: " +
                            $"builder.Services.AddRefreshTokenService<MyRefreshTokenStore>(); " +
                            $"or disable the endpoints with allowRefresh: false and allowLogout: false.");
                    }
                }
            }

            if (allowApiKeys)
            {
                app.AddApiAuthEndpoint();
            }

            if (allowUsernamePassword)
            {
                app.AddLoginAuthEndpoint();
            }

            if (allowRefresh)
            {
                app.AddRefreshEndpoint();
            }

            if (allowLogout)
            {
                app.AddLogoutEndpoint();
            }

            return app;
        }
    }
}
