using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace EasyReasy.Auth
{
    /// <summary>
    /// The 403 <see cref="OAuthResults.InsufficientScope"/> answers, its challenge read from the server's settings when it
    /// runs.
    /// </summary>
    internal sealed class OAuthInsufficientScopeResult : IResult, IStatusCodeHttpResult
    {
        private readonly IReadOnlyList<string> _requiredScopes;

        /// <summary>
        /// Initializes the result.
        /// </summary>
        /// <param name="requiredScopes">The scopes the operation needs, already checked as tokens.</param>
        public OAuthInsufficientScopeResult(IReadOnlyList<string> requiredScopes)
        {
            _requiredScopes = requiredScopes;
        }

        /// <inheritdoc />
        public int? StatusCode => StatusCodes.Status403Forbidden;

        /// <inheritdoc />
        public Task ExecuteAsync(HttpContext httpContext)
        {
            ArgumentNullException.ThrowIfNull(httpContext);

            OAuthServerSettings settings = httpContext.RequestServices.GetService<OAuthServerSettings>()
                ?? throw new InvalidOperationException(
                    $"{nameof(OAuthResults)}.{nameof(OAuthResults.InsufficientScope)} names the protected resource metadata, which needs the OAuth server: call {nameof(OAuthServerServiceCollectionExtensions.AddEasyReasyOAuthServer)} at startup.");

            httpContext.Response.StatusCode = StatusCodes.Status403Forbidden;
            httpContext.Response.Headers.WWWAuthenticate = OAuthBearerChallenge.InsufficientScope(settings, _requiredScopes);
            return Task.CompletedTask;
        }
    }
}
