using Microsoft.AspNetCore.Http;

namespace EasyReasy.Auth.OpenIdConnect
{
    /// <summary>
    /// The registered <see cref="IOpenIdConnectAuthService"/>: the application's flow bound to the application's resolver
    /// and its store of completed flows.
    /// </summary>
    /// <remarks>
    /// Scoped, so the resolver and the store may be scoped; the flow it wraps is a singleton, since it caches discovery documents and
    /// keys.
    /// </remarks>
    internal sealed class OpenIdConnectAuthService : IOpenIdConnectAuthService
    {
        private readonly OpenIdConnectCodeFlow _flow;
        private readonly IOpenIdConnectProviderResolver _resolver;
        private readonly ICompletedFlowStore _completedFlows;

        /// <summary>
        /// Initializes a new instance of the <see cref="OpenIdConnectAuthService"/> class.
        /// </summary>
        /// <param name="flow">The application's flow, built at registration.</param>
        /// <param name="resolver">The application's resolver of the providers.</param>
        /// <param name="completedFlows">The application's store of completed flows.</param>
        public OpenIdConnectAuthService(OpenIdConnectCodeFlow flow, IOpenIdConnectProviderResolver resolver, ICompletedFlowStore completedFlows)
        {
            _flow = flow;
            _resolver = resolver;
            _completedFlows = completedFlows;
        }

        /// <inheritdoc />
        public Task<OpenIdConnectAuthBeginResult?> BeginAsync(OpenIdConnectAuthBeginRequest request, HttpContext httpContext, CancellationToken cancellationToken = default)
        {
            return _flow.BeginAsync(request, _resolver, httpContext, cancellationToken);
        }

        /// <inheritdoc />
        public async Task<OpenIdConnectAuthCompletionResult> CompleteAsync(OpenIdConnectAuthorizationResponse response, string expectedCallerBinding, HttpContext httpContext, CancellationToken cancellationToken = default)
        {
            // No rules of its own: the token's identity is the account, and every one is accepted. The flow keeps one entry
            // point rather than gaining another without the rules, so that no provider package can leave its own out by
            // picking the shorter one.
            return OpenIdConnectAuthCompletionResult.From(await _flow.CompleteAsync(
                response,
                expectedCallerBinding,
                _resolver,
                OpenIdConnectProviderDecision<OpenIdConnectUserInfo, OpenIdConnectAuthCompletionResult>.Accept,
                _completedFlows,
                httpContext,
                cancellationToken));
        }
    }
}
