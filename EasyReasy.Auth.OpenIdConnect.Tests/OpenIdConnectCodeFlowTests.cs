namespace EasyReasy.Auth.OpenIdConnect.Tests
{
    /// <summary>
    /// What <see cref="OpenIdConnectCodeFlow.CompleteAsync"/> gives a provider package: its own rules run on the validated
    /// identity before the flow's, its refusal comes back as it was given, and the flow is claimed only once every rule
    /// has passed.
    /// </summary>
    [TestClass]
    public class OpenIdConnectCodeFlowTests
    {
        private const string Refusal = "wrong account";

        private static readonly string RedirectUri = OpenIdConnectAuthHarness.SigningRedirectUri(OpenIdConnectAuthHarness.PrimaryKey);

        [TestMethod]
        public async Task CompleteAsync_AccountTheProviderRulesRefuse_LeavesTheFlowToBeCompletedWithAnother()
        {
            using OpenIdConnectAuthHarness harness = OpenIdConnectAuthHarness.Create();
            FakeBrowser browser = harness.CreateBrowser();
            OpenIdConnectAuthBeginResult begun = await harness.BeginAsync(OpenIdConnectAuthHarness.CreateRequest(), browser);

            OpenIdConnectCodeFlowResult<string, string> refused = await CompleteAsync(harness, begun, browser, _ => Refusal, token => token.Claims["sub"] = "ineligible");
            int claimed = harness.CompletedFlows.CompletedFlows.Count;
            int cookiesKept = OpenIdConnectAuthHarness.CountBindingCookies(browser);
            OpenIdConnectCodeFlowResult<string, string> eligible = await CompleteAsync(harness, begun, browser, _ => null);

            Assert.IsFalse(refused.Success);
            Assert.AreEqual(Refusal, refused.ProviderRefusal);
            Assert.IsNull(refused.FailureReason);
            Assert.IsNull(refused.Identity);
            Assert.IsNull(refused.IdToken);
            Assert.AreEqual(0, claimed);
            Assert.AreEqual(1, cookiesKept);
            Assert.IsTrue(eligible.Success, eligible.ToString());
            Assert.AreEqual(1, harness.CompletedFlows.CompletedFlows.Count);
            Assert.AreEqual(0, OpenIdConnectAuthHarness.CountBindingCookies(browser));
        }

        [TestMethod]
        public async Task CompleteAsync_AccountTheProviderRulesAccept_IsHandedBackAsThePackageReadIt()
        {
            using OpenIdConnectAuthHarness harness = OpenIdConnectAuthHarness.Create();
            FakeBrowser browser = harness.CreateBrowser();
            OpenIdConnectAuthBeginResult begun = await harness.BeginAsync(OpenIdConnectAuthHarness.CreateRequest(), browser);

            OpenIdConnectCodeFlowResult<string, string> result = await CompleteAsync(harness, begun, browser, _ => null, token => token.Claims["sub"] = "eligible");

            Assert.IsTrue(result.Success, result.ToString());
            Assert.AreEqual(PackageAccount("eligible"), result.Identity);
        }

        [TestMethod]
        public async Task CompleteAsync_AcceptedAccountTheFlowsRulesRefuse_IsHandedBackAsThePackageReadIt()
        {
            using OpenIdConnectAuthHarness harness = OpenIdConnectAuthHarness.Create();
            FakeBrowser browser = harness.CreateBrowser();
            OpenIdConnectAuthBeginResult begun = await harness.BeginAsync(OpenIdConnectAuthHarness.CreateRequest(), browser);
            FakeBrowser keptCookie = browser.Clone();

            await CompleteAsync(harness, begun, browser, _ => null);
            OpenIdConnectCodeFlowResult<string, string> second = await CompleteAsync(harness, begun, keptCookie, _ => null, token => token.Claims["sub"] = "eligible");

            Assert.AreEqual(OpenIdConnectAuthFailureReason.StateAlreadyCompleted, second.FailureReason);
            Assert.AreEqual(PackageAccount("eligible"), second.Identity);
        }

        [TestMethod]
        public async Task CompleteAsync_RefusalThatAllowsNoOtherAccount_ClearsTheCookieAndClaimsNothing()
        {
            using OpenIdConnectAuthHarness harness = OpenIdConnectAuthHarness.Create();
            FakeBrowser browser = harness.CreateBrowser();
            OpenIdConnectAuthBeginResult begun = await harness.BeginAsync(OpenIdConnectAuthHarness.CreateRequest(), browser);

            OpenIdConnectCodeFlowResult<string, string> refused = await CompleteAsync(harness, begun, browser, _ => Refusal, allowsAnotherAccount: false);
            OpenIdConnectCodeFlowResult<string, string> retried = await CompleteAsync(harness, begun, browser, _ => null);

            Assert.AreEqual(Refusal, refused.ProviderRefusal);
            Assert.AreEqual(OpenIdConnectAuthFailureReason.BindingCookieMissing, retried.FailureReason);
            Assert.AreEqual(0, harness.CompletedFlows.CompletedFlows.Count);
        }

        [TestMethod]
        public async Task CompleteAsync_RefusedByTheProviderRulesAndTheFlows_IsReportedForTheProviderRulesFirst()
        {
            using OpenIdConnectAuthHarness harness = OpenIdConnectAuthHarness.Create();
            FakeBrowser browser = harness.CreateBrowser();
            OpenIdConnectAuthBeginResult begun = await harness.BeginAsync(OpenIdConnectAuthHarness.CreateRequest(acceptedAcrValues: ["mfa"]), browser);

            OpenIdConnectCodeFlowResult<string, string> result = await CompleteAsync(harness, begun, browser, _ => Refusal, token => token.Claims.Remove("acr"));

            Assert.AreEqual(Refusal, result.ProviderRefusal);
            Assert.IsNull(result.FailureReason);
        }

        [TestMethod]
        public async Task CompleteAsync_TokenThatDoesNotValidate_NeverReachesTheProviderRules()
        {
            using OpenIdConnectAuthHarness harness = OpenIdConnectAuthHarness.Create();
            FakeBrowser browser = harness.CreateBrowser();
            OpenIdConnectAuthBeginResult begun = await harness.BeginAsync(OpenIdConnectAuthHarness.CreateRequest(), browser);
            bool isAsked = false;

            OpenIdConnectCodeFlowResult<string, string> result = await CompleteAsync(harness, begun, browser, _ =>
            {
                isAsked = true;
                return Refusal;
            }, token => token.Claims["nonce"] = "another");

            Assert.AreEqual(OpenIdConnectAuthFailureReason.NonceMismatch, result.FailureReason);
            Assert.IsNull(result.ProviderRefusal);
            Assert.IsFalse(isAsked);
            Assert.AreEqual(0, OpenIdConnectAuthHarness.CountBindingCookies(browser));
        }

        [TestMethod]
        public async Task CompleteAsync_CompletedFlowWhoseRecordIsDroppedWhileAnotherCompletionClaimsIt_IsRefusedAsExpired()
        {
            // The second completion passes every check in time, and the state expires and its record is dropped while its
            // claim is on the way, so the claim itself succeeds.
            using OpenIdConnectAuthHarness harness = OpenIdConnectAuthHarness.Create();
            FakeBrowser browser = harness.CreateBrowser();
            OpenIdConnectAuthBeginResult begun = await harness.BeginAsync(OpenIdConnectAuthHarness.CreateRequest(), browser);
            FakeBrowser keptCookie = browser.Clone();
            InterceptedCompletedFlowStore store = new InterceptedCompletedFlowStore(harness.CompletedFlows, async cancellationToken =>
            {
                harness.Clock.Advance(TimeSpan.FromMinutes(10));
                await harness.CompletedFlows.DeleteExpiredAsync(harness.Clock.GetUtcNow().UtcDateTime, cancellationToken);
            });

            OpenIdConnectCodeFlowResult<string, string> first = await CompleteAsync(harness, begun, browser, _ => null);
            OpenIdConnectCodeFlowResult<string, string> second = await CompleteAsync(harness, begun, keptCookie, _ => null, store: store);

            Assert.IsTrue(first.Success, first.ToString());
            Assert.AreEqual(OpenIdConnectAuthFailureReason.ExpiredState, second.FailureReason);
        }

        [TestMethod]
        [DataRow(false, DisplayName = "the store fails")]
        [DataRow(true, DisplayName = "the request is cancelled")]
        public async Task CompleteAsync_ClaimThatThrows_ThrowsAndClearsTheCookie(bool isCancelled)
        {
            using OpenIdConnectAuthHarness harness = OpenIdConnectAuthHarness.Create();
            FakeBrowser browser = harness.CreateBrowser();
            OpenIdConnectAuthBeginResult begun = await harness.BeginAsync(OpenIdConnectAuthHarness.CreateRequest(), browser);
            using CancellationTokenSource request = new CancellationTokenSource();
            InterceptedCompletedFlowStore store = new InterceptedCompletedFlowStore(harness.CompletedFlows, cancellationToken =>
            {
                if (!isCancelled)
                {
                    throw new TimeoutException();
                }

                request.Cancel();
                return Task.FromCanceled(cancellationToken);
            });
            Task<OpenIdConnectCodeFlowResult<string, string>> completion = CompleteAsync(harness, begun, browser, _ => null, store: store, cancellationToken: request.Token);

            if (isCancelled)
            {
                await Assert.ThrowsExceptionAsync<TaskCanceledException>(() => completion);
            }
            else
            {
                await Assert.ThrowsExceptionAsync<TimeoutException>(() => completion);
            }

            Assert.AreEqual(0, OpenIdConnectAuthHarness.CountBindingCookies(browser));
        }

        [TestMethod]
        public async Task CompleteAsync_ProviderRulesThatThrow_ClearTheCookieAndClaimNothing()
        {
            using OpenIdConnectAuthHarness harness = OpenIdConnectAuthHarness.Create();
            FakeBrowser browser = harness.CreateBrowser();
            OpenIdConnectAuthBeginResult begun = await harness.BeginAsync(OpenIdConnectAuthHarness.CreateRequest(), browser);

            await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => CompleteAsync(harness, begun, browser, _ => throw new InvalidOperationException()));

            Assert.AreEqual(0, harness.CompletedFlows.CompletedFlows.Count);
            Assert.AreEqual(0, OpenIdConnectAuthHarness.CountBindingCookies(browser));
        }

        [TestMethod]
        public async Task ToString_ProviderRefusal_SaysOnlyThatThereIsOne()
        {
            using OpenIdConnectAuthHarness harness = OpenIdConnectAuthHarness.Create();
            FakeBrowser browser = harness.CreateBrowser();
            OpenIdConnectAuthBeginResult begun = await harness.BeginAsync(OpenIdConnectAuthHarness.CreateRequest(), browser);

            OpenIdConnectCodeFlowResult<string, string> result = await CompleteAsync(harness, begun, browser, _ => Refusal);

            Assert.AreEqual("OpenIdConnectCodeFlowResult { Success = false, ProviderRefusal = set }", result.ToString());
        }

        /// <summary>
        /// The account as the package under test reads it from a token, told apart from what the token itself says.
        /// </summary>
        private static string PackageAccount(string subject) => $"package:{subject}";

        /// <summary>
        /// Completes a begun flow with a fresh code and a provider package's rules, as the package would, over the
        /// harness's store unless another is given.
        /// </summary>
        private static async Task<OpenIdConnectCodeFlowResult<string, string>> CompleteAsync(
            OpenIdConnectAuthHarness harness,
            OpenIdConnectAuthBeginResult begun,
            FakeBrowser browser,
            Func<OpenIdConnectUserInfo, string?> checkProviderRules,
            Action<FakeIdTokenSettings>? customizeToken = null,
            bool allowsAnotherAccount = true,
            ICompletedFlowStore? store = null,
            CancellationToken cancellationToken = default)
        {
            string code = harness.Primary.IssueCode(begun.AuthorizationUrl, customizeToken);
            Microsoft.AspNetCore.Http.DefaultHttpContext context = harness.CreateContext(browser);
            try
            {
                return await harness.CreateFlow().CompleteAsync(
                    OpenIdConnectAuthHarness.CreateResponse(code, begun.State, RedirectUri),
                    OpenIdConnectAuthHarness.CallerBinding,
                    harness.Resolver,
                    token => checkProviderRules(token) is string refusal
                        ? OpenIdConnectProviderDecision<string, string>.Refuse(refusal, allowsAnotherAccount)
                        : OpenIdConnectProviderDecision<string, string>.Accept(PackageAccount(token.Identity.Subject)),
                    store ?? harness.CompletedFlows,
                    context,
                    cancellationToken);
            }
            finally
            {
                browser.Absorb(context.Response);
            }
        }
    }
}
