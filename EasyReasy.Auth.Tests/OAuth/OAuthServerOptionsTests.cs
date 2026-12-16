using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace EasyReasy.Auth.Tests
{
    /// <summary>
    /// The options are checked at registration, every problem in one exception, and the endpoints refuse to map without
    /// what they need.
    /// </summary>
    [TestClass]
    public class OAuthServerOptionsTests
    {
        [TestMethod]
        public void AddEasyReasyOAuthServer_InvalidOptions_ReportsEveryProblem()
        {
            OAuthServerOptions options = new OAuthServerOptions
            {
                IssuerUrl = "https://app.example/tenant",
                Resource = "https://other.example/mcp",
                ConsentPageUrl = "//evil.example/consent",
                ScopesSupported = ["has space"],
                AccessTokenLifetime = TimeSpan.Zero,
                AuthorizationCodeLifetime = TimeSpan.FromSeconds(-1),
            };

            ArgumentException exception = Assert.ThrowsException<ArgumentException>(
                () => new ServiceCollection().AddEasyReasyOAuthServer<InMemoryOAuthServerStore, FakeOAuthGrantHandler>(options));

            StringAssert.Contains(exception.Message, nameof(OAuthServerOptions.IssuerUrl));
            StringAssert.Contains(exception.Message, nameof(OAuthServerOptions.ConsentPageUrl));
            StringAssert.Contains(exception.Message, nameof(OAuthServerOptions.ScopesSupported));
            StringAssert.Contains(exception.Message, nameof(OAuthServerOptions.AccessTokenLifetime));
            StringAssert.Contains(exception.Message, nameof(OAuthServerOptions.AuthorizationCodeLifetime));
        }

        [TestMethod]
        public void FindProblems_ValidOptions_IsEmpty()
        {
            Assert.AreEqual(0, HostedOAuthServer.TestOptions().FindProblems().Count);
        }

        [TestMethod]
        public void FindProblems_InvalidOptions_ListsEachProblemOnce()
        {
            OAuthServerOptions options = new OAuthServerOptions
            {
                IssuerUrl = "https://app.example/tenant",
                Resource = "https://app.example/mcp?x=1",
                ConsentPageUrl = "//evil.example/consent",
                SweepInterval = TimeSpan.FromDays(50),
            };

            IReadOnlyList<string> problems = options.FindProblems();

            string[] expectedOptions = [nameof(OAuthServerOptions.IssuerUrl), nameof(OAuthServerOptions.Resource), nameof(OAuthServerOptions.ConsentPageUrl), nameof(OAuthServerOptions.SweepInterval)];
            Assert.AreEqual(expectedOptions.Length, problems.Count, string.Join("\n", problems));
            foreach (string option in expectedOptions)
            {
                Assert.AreEqual(1, problems.Count(problem => problem.StartsWith(option + " ", StringComparison.Ordinal)), option);
            }
        }

        [TestMethod]
        public void AddEasyReasyOAuthServer_InvalidOptions_ThrowsWhatFindProblemsFinds()
        {
            OAuthServerOptions options = HostedOAuthServer.TestOptions() with { ConsentPageUrl = "consent", RefreshTokenLifetime = TimeSpan.Zero };
            Assert.AreEqual(2, options.FindProblems().Count, "Precondition: the options have two problems, so the test cannot pass on valid ones.");

            ArgumentException exception = Assert.ThrowsException<ArgumentException>(
                () => new ServiceCollection().AddEasyReasyOAuthServer<InMemoryOAuthServerStore, FakeOAuthGrantHandler>(options));

            Assert.AreEqual(ArgumentProblems.CreateException(options.FindProblems(), nameof(OAuthServerOptions), "options").Message, exception.Message);
        }

        [TestMethod]
        [DataRow("http://app.example", DisplayName = "http off loopback")]
        [DataRow("https://app.example?x=1", DisplayName = "query")]
        [DataRow("https://app.example#x", DisplayName = "fragment")]
        [DataRow("app.example", DisplayName = "not absolute")]
        public void AddEasyReasyOAuthServer_BadIssuer_Throws(string issuer)
        {
            OAuthServerOptions options = new OAuthServerOptions { IssuerUrl = issuer, Resource = "https://app.example/mcp", ConsentPageUrl = "/consent" };

            Assert.ThrowsException<ArgumentException>(() => new ServiceCollection().AddEasyReasyOAuthServer<InMemoryOAuthServerStore, FakeOAuthGrantHandler>(options));
        }

        [TestMethod]
        public void AddEasyReasyOAuthServer_ResourceOnAnotherOrigin_Throws()
        {
            OAuthServerOptions options = new OAuthServerOptions { IssuerUrl = "https://app.example", Resource = "https://api.example/mcp", ConsentPageUrl = "/consent" };

            ArgumentException exception = Assert.ThrowsException<ArgumentException>(
                () => new ServiceCollection().AddEasyReasyOAuthServer<InMemoryOAuthServerStore, FakeOAuthGrantHandler>(options));

            StringAssert.Contains(exception.Message, "same origin");
        }

        [TestMethod]
        public void AddEasyReasyOAuthServer_SweepIntervalAndUnusedClientLifetimeNotPositive_ReportsBoth()
        {
            OAuthServerOptions options = HostedOAuthServer.TestOptions() with { SweepInterval = TimeSpan.Zero, UnusedClientLifetime = TimeSpan.FromDays(-1) };

            ArgumentException exception = Assert.ThrowsException<ArgumentException>(
                () => new ServiceCollection().AddEasyReasyOAuthServer<InMemoryOAuthServerStore, FakeOAuthGrantHandler>(options));

            StringAssert.Contains(exception.Message, nameof(OAuthServerOptions.SweepInterval));
            StringAssert.Contains(exception.Message, nameof(OAuthServerOptions.UnusedClientLifetime));
        }

        [TestMethod]
        public void AddEasyReasyOAuthServer_SweepIntervalOverAPeriodicTimersLongest_IsReportedAtRegistration()
        {
            OAuthServerOptions options = HostedOAuthServer.TestOptions() with { SweepInterval = TimeSpan.FromDays(50) };

            ArgumentException exception = Assert.ThrowsException<ArgumentException>(
                () => new ServiceCollection().AddEasyReasyOAuthServer<InMemoryOAuthServerStore, FakeOAuthGrantHandler>(options));

            StringAssert.Contains(exception.Message, "SweepInterval must be at most 49 days");
        }

        [TestMethod]
        public void AddEasyReasyOAuthServer_LoopbackHttp_IsAccepted()
        {
            OAuthServerOptions options = new OAuthServerOptions { IssuerUrl = "http://localhost:5000", Resource = "http://localhost:5000/mcp", ConsentPageUrl = "http://localhost:5173/consent" };

            new ServiceCollection().AddEasyReasyOAuthServer<InMemoryOAuthServerStore, FakeOAuthGrantHandler>(options);
        }

        [TestMethod]
        public void AddOAuthServerEndpoints_ServerNotRegistered_ThrowsAtStartup()
        {
            WebApplicationBuilder builder = WebApplication.CreateBuilder();
            builder.WebHost.UseTestServer();
            WebApplication app = builder.Build();

            InvalidOperationException exception = Assert.ThrowsException<InvalidOperationException>(() => app.AddOAuthServerEndpoints());

            StringAssert.Contains(exception.Message, "AddEasyReasyOAuthServer");
            StringAssert.Contains(exception.Message, "AddEasyReasyAuth");
        }
    }
}
