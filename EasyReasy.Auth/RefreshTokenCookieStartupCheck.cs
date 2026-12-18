using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.DependencyInjection;

namespace EasyReasy.Auth
{
    /// <summary>
    /// Checks, when the application starts and every endpoint is mapped, that the endpoints agree with
    /// <see cref="EasyReasyAuthOptions.RefreshTokenCookie"/>: an endpoint marked for the refresh-token cookie needs the
    /// option, it and the cookie's own routes (<see cref="RefreshTokenCookieOwnRouteMetadata"/>) need a registered
    /// <see cref="IRefreshTokenStore"/>, and no route the library maps, other than the cookie's own, may hold, equal or
    /// lie inside the cookie's path. Every problem fails the start in one exception.
    /// </summary>
    /// <remarks>
    /// Only routes carrying <see cref="LibraryRouteMetadata"/> are compared with the path, since an application's own
    /// endpoint may sit under it to use the cookie through the helpers. Provider packages' routes carry no marker:
    /// they never read the cookie, and its read refuses any request but a <c>POST</c> from an allowed origin wherever
    /// the cookie travels.
    /// </remarks>
    internal sealed class RefreshTokenCookieStartupCheck : IStartupFilter
    {
        /// <inheritdoc />
        /// <remarks>
        /// The check runs once the application's pipeline is built, since that is when routing gathers the endpoints the
        /// application mapped; a hosted service may start before then and see none. An exception here fails the start.
        /// </remarks>
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
        {
            return builder =>
            {
                next(builder);
                ThrowIfProblems(builder.ApplicationServices);
            };
        }

        private static void ThrowIfProblems(IServiceProvider services)
        {
            EndpointDataSource? endpoints = services.GetService<EndpointDataSource>();

            if (endpoints is null)
            {
                return;
            }

            IReadOnlyList<string> problems = FindProblems(
                endpoints.Endpoints,
                services.GetRequiredService<RefreshTokenCookie>(),
                services.GetRequiredService<IServiceProviderIsService>().IsService(typeof(IRefreshTokenStore)));

            if (problems.Count > 0)
            {
                throw new InvalidOperationException(string.Join("\n", problems));
            }
        }

        /// <summary>
        /// Finds every disagreement between the mapped endpoints and the refresh-token cookie's configuration.
        /// </summary>
        internal static IReadOnlyList<string> FindProblems(IEnumerable<Endpoint> endpoints, RefreshTokenCookie cookie, bool storeRegistered)
        {
            List<string> problems = new List<string>();
            bool anyUsesCookie = false;

            foreach (RouteEndpoint endpoint in endpoints.OfType<RouteEndpoint>())
            {
                bool marked = endpoint.Metadata.GetMetadata<RefreshTokenCookieEndpointMetadata>() != null;
                bool cookieOwnRoute = endpoint.Metadata.GetMetadata<RefreshTokenCookieOwnRouteMetadata>() != null;
                string route = endpoint.RoutePattern.RawText ?? endpoint.DisplayName ?? "(unnamed)";
                anyUsesCookie |= marked || cookieOwnRoute;

                if (marked && !cookie.IsEnabled)
                {
                    problems.Add($"The endpoint \"{route}\" keeps the refresh token in a cookie, but {RefreshTokenCookie.OptionNotSetProblem}");
                }

                if (!cookieOwnRoute
                    && cookie.Path is PathString cookiePath
                    && endpoint.Metadata.GetMetadata<LibraryRouteMetadata>() != null
                    && TryGetLiteralPath(endpoint.RoutePattern, out PathString routePath)
                    && (routePath.StartsWithSegments(cookiePath) || cookiePath.StartsWithSegments(routePath)))
                {
                    problems.Add(
                        $"The refresh-token cookie path \"{cookiePath.Value}\" overlaps the route \"{route}\". " +
                        "The cookie's path must hold only the cookie's own routes, so choose one that neither holds, equals nor lies inside another auth route, such as \"/api/auth/session\".");
                }
            }

            if (anyUsesCookie && !storeRegistered)
            {
                problems.Add(
                    $"An endpoint keeps the refresh token in a cookie, which reads the token's expiry from {nameof(IRefreshTokenStore)}, but none is registered. " +
                    RefreshTokenCookie.RegisterRefreshTokenServiceAdvice);
            }

            return problems;
        }

        /// <summary>
        /// The route's path up to its first segment that is not a plain literal; <c>false</c> when it has none.
        /// </summary>
        private static bool TryGetLiteralPath(RoutePattern pattern, out PathString path)
        {
            path = PathString.Empty;

            foreach (RoutePatternPathSegment segment in pattern.PathSegments)
            {
                if (!segment.IsSimple || segment.Parts[0] is not RoutePatternLiteralPart literal)
                {
                    break;
                }

                path = path.Add("/" + literal.Content);
            }

            return path.HasValue;
        }
    }
}
