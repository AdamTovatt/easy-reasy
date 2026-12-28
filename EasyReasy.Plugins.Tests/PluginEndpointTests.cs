using System.Net;
using System.Security.Claims;
using System.Text.RegularExpressions;
using EasyReasy.Plugins.Tests.TestUtilities;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using SampleContract;

namespace EasyReasy.Plugins.Tests
{
    /// <summary>What a running host serves of its plugins.</summary>
    [TestClass]
    public sealed class PluginEndpointTests : IDisposable
    {
        /// <summary>Signs a request in, with the roles it lists.</summary>
        private const string RolesHeader = "X-Roles";

        private readonly PluginFolders _folders = new PluginFolders();
        private readonly SampleHost _host = new SampleHost();

        [TestMethod]
        public async Task Controllers_WhateverTheyDeclare_AnswerUnderTheirPluginsAddress()
        {
            _folders.AddSample("first");
            _folders.AddSample("second");
            await using WebApplication app = await StartAsync();

            List<string> endpoints = PluginEndpointsOf(app)
                .Select(endpoint => endpoint.RoutePattern.RawText!.TrimStart('/'))
                .Order(StringComparer.Ordinal)
                .ToList();

            string[] declared = ["api/host", "api/host/relative", "api/host/version", "api/host/guarded", "api/host/for-admins", "api/host/open", "api/host/services", "api/host/route-name", "api/host/endpoint-name", "absolute", "api/escaped", "bare", "inheriting"];
            string[] expected = new[] { "first", "second" }.SelectMany(id => declared.Select(route => $"api/plugins/{id}/{route}")).Order(StringComparer.Ordinal).ToArray();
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
        public async Task Controllers_WhenTheHostGivesAPolicy_AreGuardedByItWhateverTheyDeclare()
        {
            _folders.AddSample("sample");
            _host.OnAccessTo = SignedInUnlessOpen;
            await using WebApplication app = await StartAsync();
            HttpClient client = app.GetTestClient();

            foreach (string guarded in new[] { "api/host", "api/host/relative", "api/host/guarded", "absolute", "api/escaped", "bare" })
            {
                Assert.AreEqual(HttpStatusCode.Unauthorized, (await client.GetAsync($"/api/plugins/sample/{guarded}")).StatusCode, guarded);
            }

            Assert.AreEqual("open", await client.GetStringAsync("/api/plugins/sample/api/host/open"));
            Assert.AreEqual("the host's", await client.GetStringAsync("/route-name"));
        }

        [TestMethod]
        public async Task Controllers_WhateverTheyDeclare_HaveTheHostsPolicyOnEveryAction()
        {
            _folders.AddSample("sample");
            AuthorizationPolicy policy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
            _host.OnAccessTo = attributes => policy;
            await using WebApplication app = await StartAsync();

            List<RouteEndpoint> endpoints = PluginEndpointsOf(app);

            // Among them one with a route from the root and one that allows anyone.
            Assert.IsTrue(endpoints.Any(endpoint => endpoint.RoutePattern.RawText!.EndsWith("/absolute", StringComparison.Ordinal)));
            Assert.IsTrue(endpoints.Any(endpoint => endpoint.RoutePattern.RawText!.EndsWith("/relative", StringComparison.Ordinal)));
            foreach (RouteEndpoint endpoint in endpoints)
            {
                Assert.AreSame(policy, endpoint.Metadata.GetMetadata<AuthorizationPolicy>(), endpoint.DisplayName);
                Assert.IsNull(endpoint.Metadata.GetMetadata<IAllowAnonymous>(), endpoint.DisplayName);
            }
        }

        [TestMethod]
        [DataRow("bare", "staff", HttpStatusCode.OK)]
        [DataRow("bare", "guest", HttpStatusCode.Forbidden)]
        [DataRow("api/host/guarded", "staff", HttpStatusCode.OK)]
        [DataRow("api/host/for-admins", "staff", HttpStatusCode.Forbidden)]
        [DataRow("api/host/for-admins", "admin", HttpStatusCode.Forbidden)]
        [DataRow("api/host/for-admins", "staff,admin", HttpStatusCode.OK)]
        public async Task Controllers_WhenTheHostGivesAPolicy_TakeWhoeverMeetsItAndTheActionsOwnRoles(string path, string roles, HttpStatusCode expected)
        {
            _folders.AddSample("sample");
            _host.OnAccessTo = attributes => new AuthorizationPolicyBuilder().RequireRole("staff").Build();
            await using WebApplication app = await StartAsync();
            HttpClient client = app.GetTestClient();
            client.DefaultRequestHeaders.Add(RolesHeader, roles);

            Assert.AreEqual(expected, (await client.GetAsync($"/api/plugins/sample/{path}")).StatusCode);
        }

        [TestMethod]
        public async Task Controllers_OfTwoHostsInOneServer_AreEachGuardedAsTheirOwnSays()
        {
            using PluginFolders others = new PluginFolders();
            others.AddSample("other");
            _folders.AddSample("sample");
            SampleHost otherHost = new SampleHost { OnAccessTo = SignedInUnlessOpen };
            await using WebApplication app = await StartAsync(afterLoading: mvc => otherHost.Loader()
                .LoadAll(others.Root, mvc, NullLogger.Instance));
            HttpClient client = app.GetTestClient();

            Assert.AreEqual("bare", await client.GetStringAsync("/api/plugins/sample/bare"));
            Assert.AreEqual(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/plugins/other/bare")).StatusCode);
        }

        [TestMethod]
        public async Task Controllers_WhenTheHostGivesAPolicyButDoesNotUseAuthorization_FailRatherThanAnswer()
        {
            _folders.AddSample("sample");
            _host.OnAccessTo = SignedInUnlessOpen;
            await using WebApplication app = await StartAsync(usesAuthorization: false);

            HttpResponseMessage answer = await app.GetTestClient().GetAsync("/api/plugins/sample/bare");

            Assert.AreEqual(HttpStatusCode.InternalServerError, answer.StatusCode);
            StringAssert.Contains(await answer.Content.ReadAsStringAsync(), "UseAuthorization");
        }

        [TestMethod]
        public async Task Controllers_WhenTheHostGivesNoPolicy_AreGuardedAsTheyDeclareAndByTheHostsFallback()
        {
            _folders.AddSample("sample");
            await using WebApplication app = await StartAsync(services => services.AddAuthorization(options =>
                options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build()));
            HttpClient client = app.GetTestClient();

            Assert.AreEqual(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/plugins/sample/api/host")).StatusCode);
            Assert.AreEqual("anonymous", await client.GetStringAsync("/api/plugins/sample/api/host/relative"));
        }

        [TestMethod]
        public async Task Controllers_AskingTheHostForAccess_GiveTheAttributesOfTheControllerThenTheAction()
        {
            _folders.AddSample("sample");
            List<string> given = new List<string>();
            _host.OnAccessTo = attributes =>
            {
                given.Add(string.Join(", ", attributes.Select(attribute => attribute.GetType().Name).Where(name => name is "ApiControllerAttribute" or "AllowAnonymousAttribute")));
                return null;
            };
            await using WebApplication app = await StartAsync();

            CollectionAssert.Contains(given, "ApiControllerAttribute, AllowAnonymousAttribute");
        }

        [TestMethod]
        public async Task Controllers_AskingTheHostForAccess_GiveInheritedAttributesToo()
        {
            _folders.AddSample("sample");
            List<string> given = new List<string>();
            _host.OnAccessTo = attributes =>
            {
                given.Add(string.Join(", ", attributes.Where(attribute => attribute is OpenToAnyoneAttribute or AllowAnonymousAttribute).Select(attribute => attribute.GetType().Name)));
                return null;
            };
            await using WebApplication app = await StartAsync();

            CollectionAssert.Contains(given, "OpenToAnyoneAttribute, AllowAnonymousAttribute");
        }

        [TestMethod]
        public async Task Controllers_InAHostWhoseControllersAreServices_Answer()
        {
            _folders.AddSample("sample");
            await using WebApplication app = await StartAsync(beforeLoading: mvc => mvc.AddControllersAsServices());

            Assert.AreEqual("bare", await app.GetTestClient().GetStringAsync("/api/plugins/sample/bare"));
        }

        /// <summary>Loading sees options set by an object, not by a class, which would have to be made.</summary>
        [TestMethod]
        public async Task StartAsync_WhenAClassTurnsEndpointRoutingOff_FailsRatherThanServeThePluginUnguarded()
        {
            _folders.AddSample("sample");

            OptionsValidationException exception = await Assert.ThrowsExceptionAsync<OptionsValidationException>(() =>
                StartAsync(services => services.AddSingleton<IConfigureOptions<MvcOptions>, NoEndpointRouting>()));

            StringAssert.Contains(exception.Message, "need endpoint routing");
        }

        [TestMethod]
        public async Task Controllers_WhenTheHostWouldAnswerOtherwiseLater_KeepTheAccessTheyWereLoadedWith()
        {
            _folders.AddSample("sample");
            AuthorizationPolicy policy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
            _host.OnAccessTo = attributes => policy;
            await using WebApplication app = await StartAsync(afterLoading: mvc => _host.OnAccessTo = attributes => throw new InvalidOperationException("Asked again."));

            List<RouteEndpoint> endpoints = PluginEndpointsOf(app);

            Assert.AreNotEqual(0, endpoints.Count);
            foreach (RouteEndpoint endpoint in endpoints)
            {
                Assert.AreSame(policy, endpoint.Metadata.GetMetadata<AuthorizationPolicy>(), endpoint.DisplayName);
            }
        }

        [TestMethod]
        public async Task Controllers_AppearingOnceThePluginIsLoaded_AreConfinedAndGuardedToo()
        {
            _folders.AddSample("sample");
            _host.OnAccessTo = SignedInUnlessOpen;
            await using WebApplication app = await StartAsync(afterLoading: mvc => mvc.ConfigureApplicationPartManager(parts => parts.FeatureProviders.Add(new LateGreetingControllerProvider())));
            HttpClient client = app.GetTestClient();

            Assert.AreEqual(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/plugins/sample/late")).StatusCode);
            Assert.AreEqual(HttpStatusCode.NotFound, (await client.GetAsync("/late")).StatusCode);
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
        public async Task Assets_Module_IsServedAsJavaScriptAtAnAddressWithTheHash()
        {
            AddUi();
            await using WebApplication app = await StartAsync();
            string address = UiOf(app).ModuleAddress;

            HttpResponseMessage module = await app.GetTestClient().GetAsync(address);

            StringAssert.Matches(address, new Regex("^/plugins/markdown/[0-9a-f]{32}/plugin.js$"));
            Assert.AreEqual("code", await module.Content.ReadAsStringAsync());
            Assert.AreEqual("text/javascript", module.Content.Headers.ContentType!.MediaType);
        }

        [TestMethod]
        public async Task Assets_InTheUiFolder_AreCachedForGood()
        {
            AddUi();
            await using WebApplication app = await StartAsync();

            HttpResponseMessage module = await app.GetTestClient().GetAsync(UiOf(app).ModuleAddress);

            Assert.AreEqual("public, max-age=31536000, immutable", module.Headers.GetValues("Cache-Control").Single());
        }

        [TestMethod]
        public async Task Assets_Stylesheet_IsServedAtItsAddress()
        {
            PluginFolders.Write(AddUi(), "ui/plugin.css", "a {}");
            await using WebApplication app = await StartAsync();

            Assert.AreEqual("a {}", await app.GetTestClient().GetStringAsync(UiOf(app).StylesheetAddress));
        }

        [TestMethod]
        public async Task Assets_FileOfAnUnknownType_IsServed()
        {
            PluginFolders.Write(AddUi(), "ui/fonts/table.unheard-of", "table");
            await using WebApplication app = await StartAsync();

            Assert.AreEqual("table", await app.GetTestClient().GetStringAsync($"{UiOf(app).RequestPath}/fonts/table.unheard-of"));
        }

        [TestMethod]
        [DataRow(".secret")]
        [DataRow(".hidden/file.js")]
        public async Task Assets_WhoseNameStartsWithADot_AreNotServed(string file)
        {
            PluginFolders.Write(AddUi(), $"ui/{file}", "secret");
            await using WebApplication app = await StartAsync();

            Assert.AreEqual(HttpStatusCode.NotFound, (await app.GetTestClient().GetAsync($"{UiOf(app).RequestPath}/{file}")).StatusCode);
        }

        [TestMethod]
        [DataRow("{root}/%2e%2e/plugin.json")]
        [DataRow("{root}/..%2fplugin.json")]
        [DataRow("/plugins/markdown/plugin.json")]
        [DataRow("/plugins/markdown/plugin.js")]
        [DataRow("/plugins/markdown/00000000000000000000000000000000/plugin.js")]
        public async Task Assets_OutsideTheUiFolder_AreNotServed(string path)
        {
            AddUi();
            await using WebApplication app = await StartAsync();
            PluginUi ui = UiOf(app);
            Assert.IsNull(ui.StylesheetAddress);

            // As it is written, since a Uri collapses the dots before it is sent.
            HttpContext answer = await app.GetTestServer().SendAsync(context =>
                context.Request.Path = Uri.UnescapeDataString(path.Replace("{root}", ui.RequestPath, StringComparison.Ordinal)));

            Assert.AreEqual(404, answer.Response.StatusCode);
        }

        public void Dispose()
        {
            _folders.Dispose();
        }

        /// <summary>Makes a plugin with a module, and answers its folder.</summary>
        private string AddUi()
        {
            string folder = _folders.Add("markdown", PluginFolders.Manifest("markdown"));
            PluginFolders.Write(folder, "ui/plugin.js", "code");
            return folder;
        }

        private static PluginUi UiOf(WebApplication app)
        {
            return app.Services.GetRequiredService<PluginCatalog<string, IReadOnlyList<string>>>().Uis.Single();
        }

        private static List<RouteEndpoint> PluginEndpointsOf(WebApplication app)
        {
            return app.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
                .Where(endpoint => endpoint.Metadata.GetMetadata<ControllerActionDescriptor>()?.ControllerTypeInfo.Namespace == "SamplePlugin")
                .ToList();
        }

        private static AuthorizationPolicy? SignedInUnlessOpen(IReadOnlyList<Attribute> attributes)
        {
            return attributes.OfType<OpenToAnyoneAttribute>().Any() ? null : new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
        }

        private static Task Answer(RedirectContext<CookieAuthenticationOptions> context, int status)
        {
            context.Response.StatusCode = status;
            return Task.CompletedTask;
        }

        /// <summary>Starts a host in Development, which looks at every service as it starts, with endpoints of its own named as the sample plugin's are.</summary>
        private async Task<WebApplication> StartAsync(Action<IServiceCollection>? addServices = null, int skipped = 0, bool usesAuthorization = true, Action<IMvcBuilder>? beforeLoading = null, Action<IMvcBuilder>? afterLoading = null)
        {
            WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
            builder.WebHost.UseTestServer();
            builder.Services.AddEndpointsApiExplorer();
            builder.Services.AddAuthentication("cookie").AddCookie("cookie", options => options.Events = new CookieAuthenticationEvents
            {
                OnRedirectToLogin = context => Answer(context, StatusCodes.Status401Unauthorized),
                OnRedirectToAccessDenied = context => Answer(context, StatusCodes.Status403Forbidden),
            });
            addServices?.Invoke(builder.Services);
            IMvcBuilder mvc = builder.Services.AddControllers();
            beforeLoading?.Invoke(mvc);
            PluginCatalog<string, IReadOnlyList<string>> catalog = _host.Loader()
                .LoadAll(_folders.Root, mvc, NullLogger.Instance);
            Assert.AreEqual(skipped, catalog.Skipped.Count);

            afterLoading?.Invoke(mvc);

            WebApplication app = builder.Build();
            app.UsePluginAssets(catalog.Uis);
            app.UseRouting();
            app.Use((context, next) =>
            {
                if (context.Request.Headers.TryGetValue(RolesHeader, out StringValues roles))
                {
                    context.User = new ClaimsPrincipal(new ClaimsIdentity(roles.ToString().Split(',').Select(role => new Claim(ClaimTypes.Role, role)), "test"));
                }

                return next(context);
            });
            if (usesAuthorization)
            {
                app.UseAuthorization();
            }

            app.MapGet("/route-name", () => "the host's").WithName("route-name");
            app.MapGet("/endpoint-name", () => "the host's").WithName("endpoint-name");
            app.MapControllers();
            app.MapDefaultControllerRoute();
            await app.StartAsync();
            return app;
        }

        private sealed class NoEndpointRouting : IConfigureOptions<MvcOptions>
        {
            public void Configure(MvcOptions options)
            {
                options.EnableEndpointRouting = false;
            }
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
