using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace EasyReasy.Auth.Microsoft.Tests
{
    /// <summary>
    /// The registered <see cref="IMicrosoftAuthService"/> wired to a <see cref="FakeMicrosoftIdentityProvider"/> and a
    /// fake clock, with helpers that run Begin and Complete the way a browser would carry them.
    /// </summary>
    internal sealed class MicrosoftAuthHarness : IDisposable
    {
        public const string SignInRedirectUri = "https://app.example/auth/microsoft/callback";
        public const string SigningRedirectUri = "https://app.example/sign/microsoft/callback";
        public const string CallerBinding = "user-7:record-9";

        private readonly ServiceProvider _services;
        private readonly IServiceScope _scope;

        private MicrosoftAuthHarness(ServiceProvider services, FakeTimeProvider clock, FakeMicrosoftIdentityProvider identityProvider, InMemoryCompletedFlowStore completedFlows)
        {
            _services = services;
            _scope = services.CreateScope();
            Clock = clock;
            IdentityProvider = identityProvider;
            CompletedFlows = completedFlows;
            Service = _scope.ServiceProvider.GetRequiredService<IMicrosoftAuthService>();
        }

        public FakeTimeProvider Clock { get; }

        public FakeMicrosoftIdentityProvider IdentityProvider { get; }

        public InMemoryCompletedFlowStore CompletedFlows { get; }

        public IMicrosoftAuthService Service { get; }

        public static byte[] StateKey { get; } = Enumerable.Range(1, 32).Select(value => (byte)value).ToArray();

        public static DateTimeOffset StartTime { get; } = new DateTimeOffset(2030, 1, 1, 9, 0, 0, TimeSpan.Zero);

        /// <summary>
        /// Options for the fake identity provider; each parameter replaces one valid default.
        /// </summary>
        public static MicrosoftAuthOptions CreateOptions(
            string clientId = FakeMicrosoftIdentityProvider.ClientId,
            string clientSecret = FakeMicrosoftIdentityProvider.ClientSecret,
            byte[]? stateKey = null,
            IReadOnlyList<string>? redirectUris = null,
            IReadOnlyCollection<Guid>? allowedTenantIds = null,
            string authorityBaseUrl = FakeMicrosoftIdentityProvider.Authority,
            TimeSpan? stateLifetime = null,
            TimeSpan? forcedAuthenticationAllowance = null)
        {
            return new MicrosoftAuthOptions
            {
                ClientId = clientId,
                ClientSecret = clientSecret,
                StateKey = stateKey ?? StateKey,
                RedirectUris = redirectUris ?? [SignInRedirectUri, SigningRedirectUri],
                AllowedTenantIds = allowedTenantIds,
                AuthorityBaseUrl = authorityBaseUrl,
                StateLifetime = stateLifetime ?? TimeSpan.FromMinutes(10),
                ForcedAuthenticationAllowance = forcedAuthenticationAllowance ?? ExternalSignInFreshness.DefaultForcedAuthenticationAllowance,
            };
        }

        public static MicrosoftAuthHarness Create(MicrosoftAuthOptions? options = null)
        {
            FakeTimeProvider clock = new FakeTimeProvider(StartTime);
            FakeMicrosoftIdentityProvider identityProvider = new FakeMicrosoftIdentityProvider(clock);
            InMemoryCompletedFlowStore completedFlows = new InMemoryCompletedFlowStore();

            ServiceCollection services = new ServiceCollection();
            services.AddSingleton<TimeProvider>(clock);
            services.AddEasyReasyMicrosoftAuth(options ?? CreateOptions());
            services.AddSingleton<ICompletedFlowStore>(completedFlows);
            ConfigureFakeIdentityProvider(services, identityProvider);

            return new MicrosoftAuthHarness(services.BuildServiceProvider(), clock, identityProvider, completedFlows);
        }

        /// <summary>
        /// Points the package's named HTTP client at the fake identity provider.
        /// </summary>
        public static void ConfigureFakeIdentityProvider(IServiceCollection services, FakeMicrosoftIdentityProvider identityProvider)
        {
            services.AddHttpClient(OpenIdConnectCodeFlow.HttpClientName)
                .ConfigurePrimaryHttpMessageHandler(() => identityProvider);
        }

        public static MicrosoftAuthBeginRequest CreateRequest(
            Guid? tenantId = null,
            string? requiredAuthenticationContextId = null,
            TimeSpan? maxAuthenticationAge = null,
            string? nonce = null,
            bool forceAuthentication = false,
            OpenIdConnectPrompt? prompt = null,
            string? loginHint = null,
            string redirectUri = SigningRedirectUri)
        {
            return new MicrosoftAuthBeginRequest
            {
                RedirectUri = redirectUri,
                CallerBinding = CallerBinding,
                TenantId = tenantId,
                RequiredAuthenticationContextId = requiredAuthenticationContextId,
                MaxAuthenticationAge = maxAuthenticationAge,
                Nonce = nonce,
                ForceAuthentication = forceAuthentication,
                Prompt = prompt,
                LoginHint = loginHint,
            };
        }

        /// <summary>
        /// A new browser whose cookies expire on this harness's clock.
        /// </summary>
        public FakeBrowser CreateBrowser()
        {
            return new FakeBrowser(Clock);
        }

        public async Task<OpenIdConnectAuthBeginResult> BeginAsync(MicrosoftAuthBeginRequest request, FakeBrowser browser)
        {
            DefaultHttpContext context = new DefaultHttpContext();
            browser.ApplyTo(context.Request);
            try
            {
                return await Service.BeginAsync(request, context);
            }
            finally
            {
                browser.Absorb(context.Response);
            }
        }

        /// <summary>
        /// Completes a flow the way its redirect URI page would: posting the code and state with the page's own address,
        /// the signing redirect URI unless given.
        /// </summary>
        public async Task<MicrosoftAuthCompletionResult> CompleteAsync(string code, string state, FakeBrowser browser, string redirectUri = SigningRedirectUri, string? issuer = null, string expectedCallerBinding = CallerBinding)
        {
            DefaultHttpContext context = new DefaultHttpContext();
            browser.ApplyTo(context.Request);
            MicrosoftAuthCompletionResult result = await Service.CompleteAsync(new OpenIdConnectAuthorizationResponse(code, state, issuer, redirectUri), expectedCallerBinding, context);
            browser.Absorb(context.Response);
            return result;
        }

        /// <summary>
        /// Runs a whole flow in one browser: Begin, the user signing in at the fake identity provider, and Complete.
        /// </summary>
        public async Task<MicrosoftAuthCompletionResult> SignInAsync(MicrosoftAuthBeginRequest request, Action<FakeIdTokenSettings>? customizeToken = null)
        {
            FakeBrowser browser = CreateBrowser();
            OpenIdConnectAuthBeginResult begun = await BeginAsync(request, browser);
            string code = IdentityProvider.IssueCode(begun.AuthorizationUrl, customizeToken);
            return await CompleteAsync(code, begun.State, browser, request.RedirectUri);
        }

        public void Dispose()
        {
            _scope.Dispose();
            _services.Dispose();
        }
    }
}
