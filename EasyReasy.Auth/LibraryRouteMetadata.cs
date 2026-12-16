using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace EasyReasy.Auth
{
    /// <summary>
    /// The endpoint metadata on every route this package maps, so the start-up check of
    /// <see cref="RefreshTokenCookieOptions.Path"/> can tell the library's routes from an application's own, which may
    /// sit under the path to use the refresh-token cookie through the <see cref="HttpContextExtensions"/> helpers.
    /// </summary>
    /// <remarks>
    /// Applied only through <see cref="MapGroup"/>, which every route this package maps is mapped on, so a route is
    /// tagged by being mapped there rather than by someone remembering to tag it.
    /// </remarks>
    internal sealed class LibraryRouteMetadata
    {
        private static readonly LibraryRouteMetadata Instance = new LibraryRouteMetadata();

        private LibraryRouteMetadata()
        {
        }

        /// <summary>
        /// Returns the group this package maps its routes on: every route mapped on it carries the metadata.
        /// </summary>
        /// <param name="routes">The application to map on.</param>
        /// <param name="prefix">The group's route prefix; none by default, so routes keep their full paths.</param>
        internal static RouteGroupBuilder MapGroup(IEndpointRouteBuilder routes, string prefix = "")
        {
            return routes.MapGroup(prefix).WithMetadata(Instance);
        }
    }
}
