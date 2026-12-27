using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.FileProviders;

namespace EasyReasy.Plugins
{
    /// <summary>Serves plugins' parts in the web UI.</summary>
    public static class PluginAssetsApplicationBuilderExtensions
    {
        /// <summary>
        /// Serves each of <paramref name="uis"/> (<see cref="PluginCatalog{TSection, TRegistrations}.Uis"/>), and nothing else
        /// of the plugins, at its <see cref="PluginUi.RequestPath"/>. To anyone, when it comes before authorization as it
        /// should: a browser loads modules and styles without a token.
        /// </summary>
        public static IApplicationBuilder UsePluginAssets(this IApplicationBuilder app, IEnumerable<PluginUi> uis)
        {
            foreach (PluginUi ui in uis)
            {
                app.UseStaticFiles(new StaticFileOptions
                {
                    FileProvider = new PhysicalFileProvider(ui.Folder),
                    RequestPath = ui.RequestPath,

                    // For good: the address changes with the contents.
                    OnPrepareResponse = context => context.Context.Response.Headers.CacheControl = "public, max-age=31536000, immutable",

                    // What a plugin ships for itself to read, such as fonts' tables, under any extension.
                    ServeUnknownFileTypes = true,
                });
            }

            return app;
        }
    }
}
