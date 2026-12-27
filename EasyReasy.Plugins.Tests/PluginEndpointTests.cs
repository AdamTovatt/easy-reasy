using System.Net;
using EasyReasy.Plugins.Tests.TestUtilities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SampleContract;

namespace EasyReasy.Plugins.Tests
{
    /// <summary>What a running host serves of its plugins.</summary>
    [TestClass]
    public sealed class PluginEndpointTests : IDisposable
    {
        private readonly PluginFolders _folders = new PluginFolders();

        [TestMethod]
        public async Task Controllers_WhateverTheyDeclare_AnswerUnderTheirPluginsAddressAndAreMarked()
        {
            _folders.AddSample("first");
            _folders.AddSample("second");
            await using WebApplication app = await StartAsync();

            List<string> endpoints = app.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
                .Where(endpoint => endpoint.Metadata.GetMetadata<ControllerActionDescriptor>()?.ControllerTypeInfo.Namespace == "SamplePlugin")
                .Select(endpoint => $"{endpoint.Metadata.GetMetadata<PluginEndpoint>()?.PluginId}: {endpoint.RoutePattern.RawText!.TrimStart('/')}")
                .Order(StringComparer.Ordinal)
                .ToList();

            string[] declared = ["api/host", "api/host/relative", "api/host/version", "api/host/guarded", "api/host/services", "api/host/route-name", "api/host/endpoint-name", "absolute", "api/escaped", "bare"];
            string[] expected = new[] { "first", "second" }.SelectMany(id => declared.Select(route => $"{id}: api/plugins/{id}/{route}")).Order(StringComparer.Ordinal).ToArray();
            Assert.AreEqual(string.Join('\n', expected), string.Join('\n', endpoints));
        }

        [TestMethod]
        public async Task Controllers_ReachingForTheHostsAddresses_AnswerOnlyAtTheirOwn()
        {
            _folders.AddSample("sample");
            await using WebApplication app = await StartAsync();
            HttpClient client = app.GetTestClient();

            // The version SamplePlugin.csproj references.
            Assert.AreEqual("""{"ownPackageVersion":"1.4.1.0"}""", await client.GetStringAsync("/api/plugins/sample/api/host"));
            Assert.AreEqual("true", await client.GetStringAsync("/api/plugins/sample/api/host/services"));
            Assert.AreEqual("escaped", await client.GetStringAsync("/api/plugins/sample/api/escaped"));
            foreach (string address in new[] { "/api/host", "/api/host/version", "/absolute", "/api/escaped", "/bare", "/Conventional/Bare", "/Conventional/Unrouted" })
            {
                Assert.AreEqual(HttpStatusCode.NotFound, (await client.GetAsync(address)).StatusCode, address);
            }
        }

        [TestMethod]
        public async Task Controllers_WithAnAuthorizeAttribute_AreGuardedByIt()
        {
            _folders.AddSample("sample");
            await using WebApplication app = await StartAsync();

            Assert.AreEqual(HttpStatusCode.Unauthorized, (await app.GetTestClient().GetAsync("/api/plugins/sample/api/host/guarded")).StatusCode);
        }

        [TestMethod]
        public async Task Controllers_NamingEndpointsAsTheHostDoes_LeaveTheHostsAndHaveTheirOwn()
        {
            _folders.AddSample("sample");
            await using WebApplication app = await StartAsync();
            HttpClient client = app.GetTestClient();

            Assert.AreEqual("the host's", await client.GetStringAsync("/route-name"));
            Assert.AreEqual("the host's", await client.GetStringAsync("/endpoint-name"));
            Assert.AreEqual("/api/plugins/sample/api/host/route-name", await client.GetStringAsync("/api/plugins/sample/api/host/route-name"));
            Assert.AreEqual("endpoint-name", await client.GetStringAsync("/api/plugins/sample/api/host/endpoint-name"));
            Assert.AreEqual(
                "/api/plugins/sample/api/host/endpoint-name",
                app.Services.GetRequiredService<LinkGenerator>().GetPathByName("plugins/sample/endpoint-name"));
        }

        [TestMethod]
        public async Task Controllers_WhoseRoutesAnotherProviderChanges_AreConfinedAfterIt()
        {
            _folders.AddSample("sample");
            await using WebApplication app = await StartAsync(services => services.AddSingleton<IActionDescriptorProvider, LateRouteChange>());

            Assert.AreEqual("bare", await app.GetTestClient().GetStringAsync("/api/plugins/sample/changed"));
        }

        [TestMethod]
        public async Task StartAsync_InDevelopmentWithAPluginThatWouldStopIt_ServesWithoutThePlugin()
        {
            PluginFolders.Write(_folders.AddSample("sample"), "add-needy-service", string.Empty);
            await using WebApplication app = await StartAsync(skipped: 1);

            Assert.AreEqual("the host's", await app.GetTestClient().GetStringAsync("/route-name"));
        }

        [TestMethod]
        public async Task Controllers_AreLeftOutOfTheApiDescription()
        {
            _folders.AddSample("sample");
            await using WebApplication app = await StartAsync();

            Assert.IsFalse(app.Services.GetRequiredService<IApiDescriptionGroupCollectionProvider>().ApiDescriptionGroups.Items
                .SelectMany(group => group.Items)
                .Any(description => description.ActionDescriptor is ControllerActionDescriptor));
        }

        [TestMethod]
        public async Task Assets_InTheUiFolder_AreServedForGood()
        {
            string folder = _folders.Add("markdown", PluginFolders.Manifest("markdown"));
            PluginFolders.Write(folder, "ui/plugin.js", "code");
            PluginFolders.Write(folder, "ui/plugin.css", "a {}");
            PluginFolders.Write(folder, "ui/fonts/table.unheard-of", "table");
            await using WebApplication app = await StartAsync();
            HttpClient client = app.GetTestClient();
            PluginUi ui = app.Services.GetRequiredService<PluginCatalog<string, IReadOnlyList<string>>>().Uis.Single();

            StringAssert.Matches(ui.ModuleAddress, new System.Text.RegularExpressions.Regex("^/plugins/markdown/[0-9a-f]{32}/plugin.js$"));
            HttpResponseMessage module = await client.GetAsync(ui.ModuleAddress);
            Assert.AreEqual("code", await module.Content.ReadAsStringAsync());
            Assert.AreEqual("text/javascript", module.Content.Headers.ContentType!.MediaType);
            Assert.AreEqual("public, max-age=31536000, immutable", module.Headers.GetValues("Cache-Control").Single());
            Assert.AreEqual("a {}", await client.GetStringAsync(ui.StylesheetAddress));
            Assert.AreEqual("table", await client.GetStringAsync($"{ui.RequestPath}/fonts/table.unheard-of"));
        }

        [TestMethod]
        [DataRow("{root}/%2e%2e/plugin.json")]
        [DataRow("{root}/..%2fplugin.json")]
        [DataRow("/plugins/markdown/plugin.json")]
        [DataRow("/plugins/markdown/plugin.js")]
        [DataRow("/plugins/markdown/00000000000000000000000000000000/plugin.js")]
        public async Task Assets_OutsideTheUiFolder_AreNotServed(string path)
        {
            PluginFolders.Write(_folders.Add("markdown", PluginFolders.Manifest("markdown")), "ui/plugin.js", "code");
            await using WebApplication app = await StartAsync();
            PluginUi ui = app.Services.GetRequiredService<PluginCatalog<string, IReadOnlyList<string>>>().Uis.Single();
            Assert.IsNull(ui.StylesheetAddress);

            // As it is written, since a Uri collapses the dots before it is sent.
            Microsoft.AspNetCore.Http.HttpContext answer = await app.GetTestServer().SendAsync(context =>
                context.Request.Path = Uri.UnescapeDataString(path.Replace("{root}", ui.RequestPath, StringComparison.Ordinal)));

            Assert.AreEqual(404, answer.Response.StatusCode);
        }

        public void Dispose()
        {
            _folders.Dispose();
        }

        /// <summary>Starts a host in Development, which looks at every service as it starts, with endpoints of its own named as the sample plugin's are.</summary>
        private async Task<WebApplication> StartAsync(Action<IServiceCollection>? addServices = null, int skipped = 0)
        {
            WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
            builder.WebHost.UseTestServer();
            builder.Services.AddEndpointsApiExplorer();
            builder.Services.AddAuthentication("cookie").AddCookie("cookie");
            addServices?.Invoke(builder.Services);
            IMvcBuilder mvc = builder.Services.AddControllers();
            PluginCatalog<string, IReadOnlyList<string>> catalog = new PluginLoader<ISamplePlugin, string, IReadOnlyList<string>>(new SampleHost())
                .LoadAll(_folders.Root, mvc, NullLogger.Instance);
            Assert.AreEqual(skipped, catalog.Skipped.Count);
            builder.Services.AddSingleton(catalog);

            WebApplication app = builder.Build();
            app.UsePluginAssets(catalog.Uis);
            app.UseRouting();
            app.UseAuthorization();
            app.MapGet("/route-name", () => "the host's").WithName("route-name");
            app.MapGet("/endpoint-name", () => "the host's").WithName("endpoint-name");
            app.MapControllers();
            app.MapDefaultControllerRoute();
            await app.StartAsync();
            return app;
        }

        /// <summary>Changes the route of the sample plugin's Bare action, later than any provider of an order from 0.</summary>
        private sealed class LateRouteChange : IActionDescriptorProvider
        {
            public int Order => -1;

            public void OnProvidersExecuting(ActionDescriptorProviderContext context)
            {
            }

            public void OnProvidersExecuted(ActionDescriptorProviderContext context)
            {
                context.Results.OfType<ControllerActionDescriptor>().Single(action => action.ActionName == "Bare").AttributeRouteInfo!.Template = "changed";
            }
        }
    }
}
