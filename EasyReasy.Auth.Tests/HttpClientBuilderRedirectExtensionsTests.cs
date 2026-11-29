using Microsoft.Extensions.DependencyInjection;

namespace EasyReasy.Auth.Tests
{
    /// <summary>
    /// <see cref="HttpClientBuilderRedirectExtensions.FollowNoRedirects"/> keeps a named client's primary handler from
    /// following redirects, whichever handler it is built with and whenever the application set it.
    /// </summary>
    [TestClass]
    public class HttpClientBuilderRedirectExtensionsTests
    {
        private const string ClientName = "provider";

        [TestMethod]
        public void FollowNoRedirects_DefaultHandler_DoesNotFollowRedirects()
        {
            ServiceCollection services = new ServiceCollection();
            services.AddHttpClient(ClientName).FollowNoRedirects();

            Assert.IsFalse(AllowsAutoRedirect(services));
        }

        [TestMethod]
        public void FollowNoRedirects_ApplicationsHandlerSetBefore_DoesNotFollowRedirects()
        {
            ServiceCollection services = new ServiceCollection();
            services.AddHttpClient(ClientName).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = true });
            services.AddHttpClient(ClientName).FollowNoRedirects();

            Assert.IsFalse(AllowsAutoRedirect(services));
        }

        [TestMethod]
        [DataRow(false, DisplayName = "a SocketsHttpHandler")]
        [DataRow(true, DisplayName = "an HttpClientHandler")]
        public void FollowNoRedirects_ApplicationsHandlerSetAfter_DoesNotFollowRedirects(bool clientHandler)
        {
            ServiceCollection services = new ServiceCollection();
            services.AddHttpClient(ClientName).FollowNoRedirects();
            services.AddHttpClient(ClientName).ConfigurePrimaryHttpMessageHandler(() => clientHandler
                ? new HttpClientHandler { AllowAutoRedirect = true }
                : new SocketsHttpHandler { AllowAutoRedirect = true });

            Assert.IsFalse(AllowsAutoRedirect(services));
        }

        [TestMethod]
        public void FollowNoRedirects_AnotherClient_IsLeftAlone()
        {
            ServiceCollection services = new ServiceCollection();
            services.AddHttpClient(ClientName).FollowNoRedirects();
            services.AddHttpClient("other").ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = true });
            using ServiceProvider provider = services.BuildServiceProvider();

            Assert.IsTrue(PrimaryHttpHandler.AllowsAutoRedirect(provider, "other"));
        }

        private static bool AllowsAutoRedirect(ServiceCollection services)
        {
            using ServiceProvider provider = services.BuildServiceProvider();
            return PrimaryHttpHandler.AllowsAutoRedirect(provider, ClientName);
        }
    }
}
