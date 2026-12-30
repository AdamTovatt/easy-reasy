using EasyReasy.Auth.OpenIdConnect;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace EasyReasy.Auth.Microsoft
{
    /// <summary>
    /// Extension methods for adding the Microsoft sign-in endpoints to the application.
    /// </summary>
    public static class MicrosoftAuthApplicationBuilderExtensions
    {
        /// <summary>
        /// Adds the two Microsoft sign-in endpoints. <c>POST /api/auth/microsoft/begin</c> takes an optional JSON body
        /// with a <c>loginHint</c>, sets the flow's binding cookie and returns the <c>authorizationUrl</c> to send the
        /// browser to. <c>POST /api/auth/microsoft</c> takes a JSON body with the <c>code</c>, <c>state</c> and
        /// <c>iss</c> Microsoft's redirect brought back and the <c>redirectUri</c> it arrived at (an
        /// <see cref="OpenIdConnectAuthorizationResponse"/>), and answers like the Google sign-in endpoint: 200 with the
        /// <see cref="AuthResponse"/>, or 401.
        /// </summary>
        /// <remarks>
        /// Both endpoints are anonymous (so they stay reachable when the application applies a global authorization
        /// policy) and set <c>Cache-Control: no-store</c>, matching the built-in EasyReasy.Auth endpoints. The tenant,
        /// prompt, authentication context, max authentication age and redirect URI of a sign-in come from
        /// <see cref="IMicrosoftAuthHandler.GetSignInSettingsAsync"/>, never from the browser.
        /// <para>
        /// The sign-in endpoint accepts only a <c>state</c> its own begin endpoint issued: one an application began
        /// for its own flow through <see cref="IMicrosoftAuthService"/> is refused as
        /// <see cref="OpenIdConnectAuthFailureReason.CallerBindingMismatch"/>. The rest of the sign-in endpoint is
        /// <see cref="ExternalSignInEndpoint.HandleAsync"/>, shared with every provider package: the audit record
        /// (here with <see cref="MicrosoftAuthCompletionResult.FailureDetail"/> as <see cref="ExternalAuthResult.FailureDetail"/>),
        /// the access-token cookie on success, the progressive-delay reset, and 200 or 401. Microsoft's token endpoint
        /// being unreachable or answering with a status other than 400 or 401 (a server error, a 429) or refusing the
        /// client itself, or its OpenID configuration or signing keys being unavailable, is not a refusal: it
        /// propagates as a 500 and is not audited.
        /// </para>
        /// </remarks>
        /// <param name="app">The web application.</param>
        /// <returns>The endpoints, one builder each, to add a rate limiting policy or other metadata to one of them.</returns>
        /// <exception cref="InvalidOperationException">
        /// Thrown at startup if <see cref="IMicrosoftAuthService"/> (registered by <c>AddEasyReasyMicrosoftAuth</c>),
        /// the consumer-supplied <see cref="IMicrosoftAuthHandler"/> or <see cref="ICompletedFlowStore"/>, or
        /// <see cref="IJwtTokenService"/> (registered by
        /// <c>AddEasyReasyAuth</c>) is missing from the DI container, so a misconfiguration fails fast instead of as a
        /// per-request 500.
        /// </exception>
        public static MicrosoftAuthEndpoints AddMicrosoftAuthEndpoints(this WebApplication app)
        {
            ExternalSignInEndpoint.ThrowIfServicesMissing(
                app.Services,
                nameof(AddMicrosoftAuthEndpoints),
                ExternalSignInDependency.RegisteredBy(typeof(IMicrosoftAuthService), nameof(MicrosoftAuthServiceCollectionExtensions.AddEasyReasyMicrosoftAuth)),
                ExternalSignInDependency.ImplementedByApplication(typeof(ICompletedFlowStore), "completed flow store", "MyCompletedFlowStore"),
                ExternalSignInDependency.ImplementedByApplication(typeof(IMicrosoftAuthHandler), "handler", "MyMicrosoftAuthHandler"));

            RouteHandlerBuilder begin = app.MapPost("/api/auth/microsoft/begin", async (
                [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] MicrosoftSignInBeginRequest? request,
                IMicrosoftAuthService authService,
                IMicrosoftAuthHandler handler,
                HttpContext httpContext) =>
            {
                httpContext.SetNoStoreCacheControl();

                MicrosoftSignInService signInService = new MicrosoftSignInService(authService, handler);
                MicrosoftSignInBeginResponse response = await signInService.BeginAsync(request?.LoginHint, httpContext);
                return Results.Ok(response);
            }).AllowAnonymous();

            RouteHandlerBuilder signIn = app.MapPost("/api/auth/microsoft", (
                OpenIdConnectAuthorizationResponse request,
                IMicrosoftAuthService authService,
                IMicrosoftAuthHandler handler,
                HttpContext httpContext) =>
            {
                MicrosoftSignInService signInService = new MicrosoftSignInService(authService, handler);
                return ExternalSignInEndpoint.HandleAsync(httpContext, (jwtTokenService, refreshTokenService) =>
                    signInService.AuthenticateAsync(request, jwtTokenService, refreshTokenService, httpContext));
            }).AllowAnonymous();

            return new MicrosoftAuthEndpoints
            {
                Begin = begin,
                SignIn = signIn,
            };
        }
    }
}
