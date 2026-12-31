using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace EasyReasy.Auth.OpenIdConnect.Tests
{
    [TestClass]
    public class OpenIdConnectAuthServiceCollectionExtensionsTests
    {
        [TestMethod]
        public void AddEasyReasyOpenIdConnectAuth_ValidOptions_RegistersTheServiceAndTheSystemClock()
        {
            ServiceCollection services = new ServiceCollection();

            services.AddEasyReasyOpenIdConnectAuth(OpenIdConnectAuthHarness.CreateOptions());
            services.AddScoped<IOpenIdConnectProviderResolver, FakeProviderResolver>();
            services.AddScoped<ICompletedFlowStore, InMemoryCompletedFlowStore>();
            using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
            using IServiceScope scope = provider.CreateScope();

            Assert.IsNotNull(scope.ServiceProvider.GetRequiredService<IOpenIdConnectAuthService>());
            Assert.AreSame(TimeProvider.System, provider.GetRequiredService<TimeProvider>());
        }

        [TestMethod]
        public void AddEasyReasyOpenIdConnectAuth_NoCompletedFlowStoreRegistered_ResolvingTheServiceNamesTheStore()
        {
            ServiceCollection services = new ServiceCollection();
            services.AddEasyReasyOpenIdConnectAuth(OpenIdConnectAuthHarness.CreateOptions());
            services.AddScoped<IOpenIdConnectProviderResolver, FakeProviderResolver>();
            using ServiceProvider provider = services.BuildServiceProvider();
            using IServiceScope scope = provider.CreateScope();

            InvalidOperationException exception = Assert.ThrowsException<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<IOpenIdConnectAuthService>());

            StringAssert.Contains(exception.Message, nameof(ICompletedFlowStore));
        }

        [TestMethod]
        public async Task AddOpenIdConnectCodeFlowDependencies_CalledByTwoPackages_SweepsTheScopedStoreOnceForFlowsExpiredBeyondTheClockSkew()
        {
            FakeTimeProvider clock = new FakeTimeProvider(OpenIdConnectAuthHarness.StartTime);
            InMemoryCompletedFlowStore store = new InMemoryCompletedFlowStore();
            // Kept past its expiry by the clock skew, since another instance's clock may run behind this one's.
            DateTime dropped = clock.GetUtcNow().UtcDateTime - ExternalSignInClockSkew.Allowance;
            await store.TryClaimAsync("dropped", dropped);
            await store.TryClaimAsync("kept", dropped.AddSeconds(1));
            ServiceCollection services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton<TimeProvider>(clock);
            services.AddScoped<ICompletedFlowStore>(_ => store);
            services.AddEasyReasyOpenIdConnectAuth(OpenIdConnectAuthHarness.CreateOptions());
            services.AddOpenIdConnectCodeFlowDependencies();
            using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);

            CompletedFlowSweep sweep = provider.GetServices<IHostedService>().OfType<CompletedFlowSweep>().Single();
            await sweep.SweepOnceAsync(CancellationToken.None);

            Assert.AreEqual(TimeSpan.FromHours(1), sweep.Interval);
            CollectionAssert.AreEqual(new[] { "kept" }, store.CompletedFlows.Keys.ToArray());
        }

        [TestMethod]
        public void AddEasyReasyOpenIdConnectAuth_TheProviderHttpClientsHandler_DoesNotFollowRedirects()
        {
            ServiceCollection services = new ServiceCollection();
            services.AddEasyReasyOpenIdConnectAuth(OpenIdConnectAuthHarness.CreateOptions());
            using ServiceProvider provider = services.BuildServiceProvider();

            Assert.IsFalse(PrimaryHttpHandler.AllowsAutoRedirect(provider, OpenIdConnectCodeFlow.HttpClientName));
        }

        [TestMethod]
        public void AddOpenIdConnectProviderHttpClient_ApplicationsOwnPrimaryHandlerRegisteredFirst_IsSetNotToFollowRedirects()
        {
            ServiceCollection services = new ServiceCollection();
            services.AddHttpClient(OpenIdConnectCodeFlow.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = true });
            services.AddOpenIdConnectProviderHttpClient();
            using ServiceProvider provider = services.BuildServiceProvider();

            Assert.IsFalse(PrimaryHttpHandler.AllowsAutoRedirect(provider, OpenIdConnectCodeFlow.HttpClientName));
        }

        [TestMethod]
        public void AddEasyReasyOpenIdConnectAuth_ApplicationsOwnPrimaryHandlerRegisteredAfter_IsSetNotToFollowRedirects()
        {
            // An application setting a proxy after registering the package replaces the handler; redirects stay off.
            ServiceCollection services = new ServiceCollection();
            services.AddEasyReasyOpenIdConnectAuth(OpenIdConnectAuthHarness.CreateOptions());
            services.AddHttpClient(OpenIdConnectCodeFlow.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = true });
            using ServiceProvider provider = services.BuildServiceProvider();

            Assert.IsInstanceOfType<HttpClientHandler>(PrimaryHttpHandler.Of(provider, OpenIdConnectCodeFlow.HttpClientName));
            Assert.IsFalse(PrimaryHttpHandler.AllowsAutoRedirect(provider, OpenIdConnectCodeFlow.HttpClientName));
        }

        [TestMethod]
        public void AddEasyReasyOpenIdConnectAuth_NoResolverRegistered_ResolvingTheServiceSaysHowToRegisterOne()
        {
            ServiceCollection services = new ServiceCollection();
            services.AddEasyReasyOpenIdConnectAuth(OpenIdConnectAuthHarness.CreateOptions());
            using ServiceProvider provider = services.BuildServiceProvider();
            using IServiceScope scope = provider.CreateScope();

            InvalidOperationException exception = Assert.ThrowsException<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<IOpenIdConnectAuthService>());

            StringAssert.Contains(exception.Message, nameof(IOpenIdConnectProviderResolver));
        }

        [TestMethod]
        public void AddEasyReasyOpenIdConnectAuth_ClockAlreadyRegistered_KeepsIt()
        {
            ServiceCollection services = new ServiceCollection();
            TimeProvider clock = new EasyReasy.Auth.Tests.FakeTimeProvider(OpenIdConnectAuthHarness.StartTime);
            services.AddSingleton(clock);

            services.AddEasyReasyOpenIdConnectAuth(OpenIdConnectAuthHarness.CreateOptions());
            using ServiceProvider provider = services.BuildServiceProvider();

            Assert.AreSame(clock, provider.GetRequiredService<TimeProvider>());
        }

        [TestMethod]
        public async Task AddEasyReasyOpenIdConnectAuth_StateKeyChangedAfterRegistration_StillOpensStatesSealedBefore()
        {
            byte[] stateKey = OpenIdConnectAuthHarness.StateKey.ToArray();
            using OpenIdConnectAuthHarness harness = OpenIdConnectAuthHarness.Create(OpenIdConnectAuthHarness.CreateOptions(stateKey: stateKey));
            Array.Fill(stateKey, (byte)0);

            OpenIdConnectAuthCompletionResult result = await harness.SignInAsync(OpenIdConnectAuthHarness.CreateRequest());

            Assert.IsTrue(result.Success, result.FailureReason?.ToString());
        }

        [TestMethod]
        public void ForcedAuthenticationAllowance_NotSet_IsTheSharedDefault()
        {
            Assert.AreEqual(
                ExternalSignInFreshness.DefaultForcedAuthenticationAllowance,
                new OpenIdConnectAuthOptions { StateKey = OpenIdConnectAuthHarness.StateKey }.ForcedAuthenticationAllowance);
        }

        [TestMethod]
        public void AddEasyReasyOpenIdConnectAuth_SeveralProblems_ReportsEveryOneInOneException()
        {
            ServiceCollection services = new ServiceCollection();

            ArgumentException exception = Assert.ThrowsException<ArgumentException>(() => services.AddEasyReasyOpenIdConnectAuth(
                OpenIdConnectAuthHarness.CreateOptions(stateKey: new byte[16], stateLifetime: TimeSpan.Zero, forcedAuthenticationAllowance: TimeSpan.FromSeconds(-1))));

            StringAssert.Contains(exception.Message, nameof(OpenIdConnectAuthOptions.StateKey));
            StringAssert.Contains(exception.Message, nameof(OpenIdConnectAuthOptions.StateLifetime));
            StringAssert.Contains(exception.Message, nameof(OpenIdConnectAuthOptions.ForcedAuthenticationAllowance));
        }

        [TestMethod]
        public void OpenIdConnectCodeFlow_InvalidOptions_ThrowsAtConstruction()
        {
            using OpenIdConnectAuthHarness harness = OpenIdConnectAuthHarness.Create();

            Assert.ThrowsException<ArgumentException>(() => harness.CreateFlow(OpenIdConnectAuthHarness.CreateOptions(stateKey: new byte[31])));
        }
    }
}
