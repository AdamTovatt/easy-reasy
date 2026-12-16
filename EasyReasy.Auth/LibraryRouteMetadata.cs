namespace EasyReasy.Auth
{
    /// <summary>
    /// The endpoint metadata on every route this package maps, so the start-up check of
    /// <see cref="RefreshTokenCookieOptions.Path"/> can tell the library's routes from an application's own, which may
    /// sit under the path to use the refresh-token cookie through the <see cref="HttpContextExtensions"/> helpers.
    /// </summary>
    internal sealed class LibraryRouteMetadata
    {
        internal static readonly LibraryRouteMetadata Instance = new LibraryRouteMetadata();

        private LibraryRouteMetadata()
        {
        }
    }
}
