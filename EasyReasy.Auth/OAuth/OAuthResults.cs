using Microsoft.AspNetCore.Http;

namespace EasyReasy.Auth
{
    /// <summary>
    /// Responses an endpoint open to OAuth connections answers with, as the MCP authorization spec asks of a protected
    /// resource.
    /// </summary>
    public static class OAuthResults
    {
        /// <summary>
        /// Refuses a connection whose token lacks a scope the operation needs: 403 with
        /// <c>WWW-Authenticate: Bearer error="insufficient_scope", scope="...", resource_metadata="..."</c>, the
        /// <c>resource_metadata</c> being the server's protected resource metadata, so the client can ask the person for
        /// the scopes and retry (step-up authorization).
        /// </summary>
        /// <remarks>
        /// Your application decides that a token lacks a scope, as your <see cref="IOAuthGrantHandler"/> decides what an
        /// approval grants: the server puts no granted scope on a token, since an app decides a connection's access from
        /// its own grant records, and a scope claim the server added later would sit beside this helper without
        /// breaking it. Return it from a minimal API endpoint, an endpoint filter or an MVC action, or call
        /// <see cref="IResult.ExecuteAsync"/> on it from middleware. It needs
        /// <see cref="OAuthServerServiceCollectionExtensions.AddEasyReasyOAuthServer{TStore, THandler}"/>.
        /// </remarks>
        /// <param name="requiredScopes">Every scope the operation needs, not only the missing ones, as the spec asks, so
        /// the client can ask for them all at once. A repeated scope is written once.</param>
        /// <returns>The result; executing it throws <see cref="InvalidOperationException"/> when the OAuth server is not
        /// registered.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="requiredScopes"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="requiredScopes"/> is empty, or holds a value that is not a
        /// scope token (printable ASCII without spaces, quotes or backslashes).</exception>
        public static IResult InsufficientScope(params IEnumerable<string> requiredScopes)
        {
            ArgumentNullException.ThrowIfNull(requiredScopes);

            string[] scopes = requiredScopes.Distinct(StringComparer.Ordinal).ToArray();
            if (scopes.Length == 0)
            {
                throw new ArgumentException("Name at least one scope the operation needs.", nameof(requiredScopes));
            }

            if (!scopes.All(OAuthScope.IsValidToken))
            {
                throw new ArgumentException($"The required scopes must be {OAuthScope.TokenRule}.", nameof(requiredScopes));
            }

            return new OAuthInsufficientScopeResult(scopes);
        }
    }
}
