using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;

namespace EasyReasy.Auth.OpenIdConnect
{
    /// <summary>
    /// The OpenID Connect authorization code flow with PKCE, as a confidential client: the one home of the flow that
    /// <see cref="IOpenIdConnectAuthService"/> and provider packages such as <c>EasyReasy.Auth.Microsoft</c> are built on.
    /// An application uses <see cref="IOpenIdConnectAuthService"/>; this type is for a package that adds a provider's
    /// own rules.
    /// </summary>
    /// <remarks>
    /// Begin stores nothing: it seals everything completion needs (the PKCE verifier, the nonce, the provider, the rules)
    /// in an encrypted <c>state</c> and binds it to the browser with a cookie. A flow completes once: when every check has
    /// passed, the provider package's own among them, completion claims the flow's id in the application's
    /// <see cref="ICompletedFlowStore"/>, and a second completion of the same state is refused as
    /// <see cref="OpenIdConnectAuthFailureReason.StateAlreadyCompleted"/>. Build one per state key and keep it for the
    /// application's lifetime: it caches each provider's discovery document and keys.
    /// </remarks>
    public sealed class OpenIdConnectCodeFlow
    {
        /// <summary>
        /// The name of the <see cref="HttpClient"/> the flow calls providers with (discovery documents, key sets and token
        /// endpoints), registered by
        /// <see cref="OpenIdConnectAuthServiceCollectionExtensions.AddOpenIdConnectProviderHttpClient"/> not to follow
        /// redirects. Configure it with <c>services.AddHttpClient(name)</c> to add a proxy or a timeout.
        /// </summary>
        public const string HttpClientName = "EasyReasy.Auth.OpenIdConnect";

        /// <summary>
        /// The name prefix of the binding cookie every flow of this engine sets, a provider package's included, so one
        /// browser holds at most <see cref="FlowBindingCookie.MaxPendingFlows"/> of them across every OpenID Connect
        /// provider.
        /// </summary>
        public const string BindingCookieNamePrefix = "__Host-easyreasy-oidc-";

        /// <summary>
        /// The binding cookie every flow of this engine sets.
        /// </summary>
        private static readonly FlowBindingCookie BindingCookie = new FlowBindingCookie(BindingCookieNamePrefix);

        /// <summary>
        /// The claims the request's max age, acr and amr rules ask for, which a required claim may not name.
        /// </summary>
        private static readonly IReadOnlySet<string> ReservedClaimRequests = new HashSet<string>(StringComparer.Ordinal) { "auth_time", "acr", "amr" };

        /// <summary>
        /// The required claim values of a request or state that names none.
        /// </summary>
        private static readonly IReadOnlyDictionary<string, string> NoRequiredClaims = new Dictionary<string, string>();

        private readonly TimeSpan _stateLifetime;
        private readonly JsonSealer _stateSealer;
        private readonly OpenIdConnectDiscovery _discovery;
        private readonly OpenIdConnectTokenEndpointClient _tokenEndpointClient;
        private readonly OpenIdConnectIdTokenValidator _idTokenValidator;
        private readonly TimeProvider _timeProvider;
        private readonly bool _requiresProviderKeySegment;
        private readonly TimeSpan _forcedAuthenticationAllowance;

        /// <summary>
        /// Builds a flow. The state key is copied now.
        /// </summary>
        /// <param name="options">The state key and lifetime, and the forced authentication allowance.</param>
        /// <param name="httpClientFactory">Creates the <see cref="HttpClientName"/> client.</param>
        /// <param name="timeProvider">The clock state expiry, token lifetime and the max authentication age are checked
        /// against.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        /// <exception cref="ArgumentException">The options are invalid (<see cref="OpenIdConnectAuthOptions.FindProblems"/>),
        /// every problem reported at once.</exception>
        public OpenIdConnectCodeFlow(OpenIdConnectAuthOptions options, IHttpClientFactory httpClientFactory, TimeProvider timeProvider)
            : this(options, httpClientFactory, timeProvider, requiresProviderKeySegment: false)
        {
        }

        /// <summary>
        /// Builds a flow as the public constructor does, with or without the provider key rule.
        /// </summary>
        /// <param name="options">The state key and lifetime.</param>
        /// <param name="httpClientFactory">Creates the <see cref="HttpClientName"/> client.</param>
        /// <param name="timeProvider">The clock the flow's times are checked against.</param>
        /// <param name="requiresProviderKeySegment">Whether every begin's redirect URI must have the provider key as a
        /// whole path segment: set for the application's flow, whose providers may come from its own data, one per
        /// customer, so each must answer at a redirect URI of its own, and completion's redirect URI check is then what
        /// tells one provider's response from another's (the mix-up defence). A provider package whose providers share
        /// one redirect URI by design (Microsoft's tenants of one app registration) builds its flow without it.</param>
        internal OpenIdConnectCodeFlow(OpenIdConnectAuthOptions options, IHttpClientFactory httpClientFactory, TimeProvider timeProvider, bool requiresProviderKeySegment)
        {
            ArgumentNullException.ThrowIfNull(options);
            ArgumentNullException.ThrowIfNull(httpClientFactory);
            ArgumentNullException.ThrowIfNull(timeProvider);

            ArgumentProblems.ThrowIfAny(options.FindProblems(), nameof(OpenIdConnectAuthOptions), nameof(options));

            _stateLifetime = options.StateLifetime;
            // Its own sealer under the state key, never a cipher from DI, which may be the one protecting MFA secrets.
            _stateSealer = new JsonSealer(options.StateKey);
            _discovery = new OpenIdConnectDiscovery(httpClientFactory);
            _tokenEndpointClient = new OpenIdConnectTokenEndpointClient(httpClientFactory);
            _idTokenValidator = new OpenIdConnectIdTokenValidator(_discovery, timeProvider);
            _timeProvider = timeProvider;
            _requiresProviderKeySegment = requiresProviderKeySegment;
            _forcedAuthenticationAllowance = options.ForcedAuthenticationAllowance;
        }

        /// <summary>
        /// Begins a flow: resolves the provider the request names, builds its authorize URL and the encrypted
        /// <c>state</c>, and binds the flow to the browser by setting a short-lived cookie on
        /// <paramref name="httpContext"/>'s response.
        /// </summary>
        /// <param name="request">What the flow asks of the provider and what its completion will check.</param>
        /// <param name="resolver">Resolves <see cref="OpenIdConnectAuthBeginRequest.ProviderKey"/>; completion resolves the
        /// same key again.</param>
        /// <param name="httpContext">The request from the browser that will complete the flow.</param>
        /// <param name="cancellationToken">Cancels resolving the provider and fetching its discovery document.</param>
        /// <returns>The authorize URL to send the browser to, and the <c>state</c>; or null when the provider key is blank
        /// or resolves to no provider, which may be the browser's doing (no cookie is set).</returns>
        /// <exception cref="ArgumentException">The request is invalid for the provider, every problem reported at once. No
        /// cookie is set.</exception>
        /// <exception cref="InvalidOperationException">The provider's discovery document could not be retrieved or is not
        /// one it may use.</exception>
        public async Task<OpenIdConnectAuthBeginResult?> BeginAsync(
            OpenIdConnectAuthBeginRequest request,
            IOpenIdConnectProviderResolver resolver,
            HttpContext httpContext,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(request);
            ArgumentNullException.ThrowIfNull(resolver);
            ArgumentNullException.ThrowIfNull(httpContext);

            if (string.IsNullOrWhiteSpace(request.ProviderKey))
            {
                return null;
            }

            OpenIdConnectProvider? provider = await resolver.FindProviderAsync(request.ProviderKey, cancellationToken);
            if (provider == null)
            {
                return null;
            }

            ValidateBegin(provider, request, _requiresProviderKeySegment);

            OpenIdConnectConfiguration configuration = await _discovery.GetAsync(provider, cancellationToken);

            string codeVerifier = SecureToken.Generate();
            string nonce = request.Nonce ?? SecureToken.Generate();
            // max_age is whole seconds, so a fraction is dropped: the provider and completion then apply the same limit.
            long? maxAgeSeconds = request.MaxAuthenticationAge is TimeSpan maxAge ? (long)maxAge.TotalSeconds : null;
            FlowBinding binding = BindingCookie.Issue(httpContext, _stateLifetime);
            DateTimeOffset now = _timeProvider.GetUtcNow();

            OpenIdConnectState state = new OpenIdConnectState
            {
                FlowId = binding.FlowId,
                BindingCookieHash = binding.ValueHash,
                CodeVerifier = codeVerifier,
                Nonce = nonce,
                ProviderKey = request.ProviderKey,
                Issuer = provider.Issuer.Value,
                ClientId = provider.ClientId,
                RedirectUri = request.RedirectUri,
                CallerBinding = request.CallerBinding,
                ExpiresAtUnixSeconds = (now + _stateLifetime).ToUnixTimeSeconds(),
                BeganAtUnixSeconds = now.ToUnixTimeSeconds(),
                ForcesAuthentication = request.ForceAuthentication,
                MaxAuthenticationAgeSeconds = maxAgeSeconds,
                AcceptedAcrValues = request.AcceptedAcrValues?.ToList(),
                AcceptedAmrValues = request.AcceptedAmrValues?.ToList(),
                RequiredClaimValues = request.RequiredClaimValues?.ToDictionary(StringComparer.Ordinal),
                ExpectedIdentity = request.ExpectedIdentity,
            };
            string protectedState = _stateSealer.Seal(state);

            Dictionary<string, string?> parameters = new Dictionary<string, string?>
            {
                ["client_id"] = provider.ClientId,
                ["response_type"] = "code",
                ["redirect_uri"] = request.RedirectUri,
                // Never form_post: a cross-site POST would not carry the SameSite=Lax binding cookie.
                ["response_mode"] = "query",
                ["scope"] = provider.Scope,
                ["state"] = protectedState,
                ["nonce"] = nonce,
                ["code_challenge"] = OAuthPkce.CreateS256Challenge(codeVerifier),
                ["code_challenge_method"] = "S256",
            };

            if (CreatePrompt(request) is string prompt)
            {
                parameters["prompt"] = prompt;
            }

            if (request.LoginHint != null)
            {
                parameters["login_hint"] = request.LoginHint;
            }

            if (maxAgeSeconds is long seconds)
            {
                parameters["max_age"] = seconds.ToString(CultureInfo.InvariantCulture);
            }

            // Completion checks auth_time against a max age and a forced authentication, so Begin asks for it with either.
            if (CreateClaimsRequest(request, asksForAuthTime: maxAgeSeconds != null || request.ForceAuthentication) is string claims)
            {
                parameters["claims"] = claims;
            }

            string authorizationUrl = QueryHelpers.AddQueryString(configuration.AuthorizationEndpoint, parameters);
            return new OpenIdConnectAuthBeginResult(authorizationUrl, protectedState);
        }

        /// <summary>
        /// Completes a flow from what the provider's redirect brought back: checks the state, the browser binding, the caller
        /// binding and where the response arrived, resolves the flow's provider again, checks the <c>iss</c> parameter,
        /// redeems the code, validates the ID token, applies the provider package's own rules and then the rules the flow was
        /// begun with, and last claims the flow, so no other completion of it succeeds.
        /// </summary>
        /// <remarks>
        /// Only a completion that passed every check claims the flow, so a refused account leaves the state unused. The
        /// binding cookie of a state that can be opened is cleared by every outcome but one: a refusal by
        /// <paramref name="checkProviderRules"/> whose
        /// <see cref="OpenIdConnectProviderDecision{TIdentity, TRefusal}.AllowsAnotherAccount"/> is true keeps it, so the
        /// person can go back to the provider and complete the same flow with an account the rules accept.
        /// </remarks>
        /// <typeparam name="TIdentity">The package's own type for an account, handed back as
        /// <see cref="OpenIdConnectCodeFlowResult{TIdentity, TRefusal}.Identity"/>.</typeparam>
        /// <typeparam name="TRefusal">What the package refuses with, handed back as
        /// <see cref="OpenIdConnectCodeFlowResult{TIdentity, TRefusal}.ProviderRefusal"/>. The flow never looks inside it,
        /// so it is any class the package chooses, a reason or its whole completion result, and not a narrower contract of
        /// the flow's: a package can change its choice without a change here, and may refuse with reasons of its own as well
        /// as the flow's.</typeparam>
        /// <param name="response">The code, state and <c>iss</c> from the redirect, and the redirect URI it arrived at.</param>
        /// <param name="expectedCallerBinding">The caller binding the completing endpoint begins its own flows with. A flow
        /// begun with another is refused as <see cref="OpenIdConnectAuthFailureReason.CallerBindingMismatch"/> before its
        /// code is redeemed, so an endpoint never accepts a flow begun by another endpoint with other rules.</param>
        /// <param name="resolver">Resolves the provider key sealed in the state.</param>
        /// <param name="checkProviderRules">Reads the account from a validated token and applies the package's own rules to
        /// it, such as which tenants it accepts: accepts it, or refuses it and says whether another account may be tried.
        /// Runs before the flow's own rules, so an account is refused for what it is before it is refused for how it signed
        /// in.</param>
        /// <param name="completedFlows">The application's record of completed flows, which every completion goes through,
        /// so no package can leave it out.</param>
        /// <param name="httpContext">The request from the browser completing the flow; its binding cookie is read from the
        /// request and cleared on the response, except as the remarks say.</param>
        /// <param name="cancellationToken">Cancels the calls to the provider and the store.</param>
        /// <returns>The outcome, with the account the package accepted on success and when the flow's own rules refused
        /// it.</returns>
        /// <exception cref="HttpRequestException">The provider's token endpoint could not be reached, or answered with an
        /// unsuccessful status other than 400 or 401 (a server error, or a 429 throttle). An outage is not a refusal, so it
        /// is not reported as one.</exception>
        /// <exception cref="InvalidOperationException">The provider's discovery document or keys could not be retrieved
        /// or are not ones it may use, its token endpoint refused the client itself (an error other than
        /// <c>invalid_grant</c> or <c>invalid_request</c>, such as <c>invalid_client</c>), or its token response was
        /// longer than 1 MiB.</exception>
        /// <exception cref="TaskCanceledException">The token endpoint did not answer in full within the
        /// <see cref="HttpClientName"/> client's timeout.</exception>
        public async Task<OpenIdConnectCodeFlowResult<TIdentity, TRefusal>> CompleteAsync<TIdentity, TRefusal>(
            OpenIdConnectAuthorizationResponse response,
            string expectedCallerBinding,
            IOpenIdConnectProviderResolver resolver,
            Func<OpenIdConnectUserInfo, OpenIdConnectProviderDecision<TIdentity, TRefusal>> checkProviderRules,
            ICompletedFlowStore completedFlows,
            HttpContext httpContext,
            CancellationToken cancellationToken = default)
            where TIdentity : class
            where TRefusal : class
        {
            ArgumentNullException.ThrowIfNull(response);
            ArgumentNullException.ThrowIfNull(expectedCallerBinding);
            ArgumentNullException.ThrowIfNull(resolver);
            ArgumentNullException.ThrowIfNull(checkProviderRules);
            ArgumentNullException.ThrowIfNull(completedFlows);
            ArgumentNullException.ThrowIfNull(httpContext);

            OpenIdConnectState? flow = _stateSealer.Open<OpenIdConnectState>(response.State);
            if (flow == null)
            {
                return OpenIdConnectCodeFlowResult<TIdentity, TRefusal>.Failed(OpenIdConnectAuthFailureReason.InvalidState);
            }

            FlowBinding binding = new FlowBinding(flow.FlowId, flow.BindingCookieHash);
            FlowBindingCookieCheck bindingCheck = BindingCookie.Check(httpContext, binding);
            bool allowsAnotherAccount = false;
            try
            {
                OpenIdConnectIdTokenValidationResult validation = await RedeemAsync(flow, bindingCheck, response, expectedCallerBinding, resolver, cancellationToken);
                if (!validation.IsValid)
                {
                    return OpenIdConnectCodeFlowResult<TIdentity, TRefusal>.Failed(validation.FailureReason.Value);
                }

                OpenIdConnectProviderDecision<TIdentity, TRefusal> decision = checkProviderRules(validation.UserInfo);
                if (!decision.IsAccepted)
                {
                    allowsAnotherAccount = decision.AllowsAnotherAccount;
                    return OpenIdConnectCodeFlowResult<TIdentity, TRefusal>.RefusedByProvider(decision.Refusal);
                }

                // Freshness last, so a token that is both stale and of the wrong kind is reported for its kind.
                OpenIdConnectAuthFailureReason? refusal = CheckFlowRules(validation.UserInfo, flow)
                    ?? ToRefusal(ReadFreshness(flow).Check(validation.UserInfo.AuthenticationTime, _timeProvider));
                if (refusal is OpenIdConnectAuthFailureReason refusalReason)
                {
                    return OpenIdConnectCodeFlowResult<TIdentity, TRefusal>.Refused(refusalReason, decision.Identity);
                }

                // After every rule, so only a completion that passed them uses the flow up.
                if (!await completedFlows.TryClaimAsync(flow.FlowId, DateTimeOffset.FromUnixTimeSeconds(flow.ExpiresAtUnixSeconds).UtcDateTime, cancellationToken))
                {
                    return OpenIdConnectCodeFlowResult<TIdentity, TRefusal>.Refused(OpenIdConnectAuthFailureReason.StateAlreadyCompleted, decision.Identity);
                }

                // Checked again once the claim is made, not before it: a record is dropped only after the expiry, so a claim
                // won before the expiry is the first, and one won after it may not be.
                if (IsExpired(flow))
                {
                    return OpenIdConnectCodeFlowResult<TIdentity, TRefusal>.Failed(OpenIdConnectAuthFailureReason.ExpiredState);
                }

                return OpenIdConnectCodeFlowResult<TIdentity, TRefusal>.Succeeded(decision.Identity, validation.IdToken, validation.SigningKey, DateTimeOffset.FromUnixTimeSeconds(flow.BeganAtUnixSeconds));
            }
            finally
            {
                // A throw clears it too. Kept only for another account to be tried (see the remarks).
                if (!allowsAnotherAccount)
                {
                    BindingCookie.Clear(httpContext, binding);
                }
            }
        }

        /// <summary>
        /// The part of a completion before any rule about the account: checks the opened state against the browser, the
        /// caller and the response, redeems the code with the flow's provider and validates the ID token it gives.
        /// </summary>
        private async Task<OpenIdConnectIdTokenValidationResult> RedeemAsync(
            OpenIdConnectState flow,
            FlowBindingCookieCheck bindingCheck,
            OpenIdConnectAuthorizationResponse response,
            string expectedCallerBinding,
            IOpenIdConnectProviderResolver resolver,
            CancellationToken cancellationToken)
        {
            // Expiry first: an expired flow's cookie has expired with it, and the state is the accurate reason.
            if (IsExpired(flow))
            {
                return OpenIdConnectIdTokenValidationResult.Invalid(OpenIdConnectAuthFailureReason.ExpiredState);
            }

            if (bindingCheck != FlowBindingCookieCheck.Matches)
            {
                return OpenIdConnectIdTokenValidationResult.Invalid(bindingCheck == FlowBindingCookieCheck.Missing
                    ? OpenIdConnectAuthFailureReason.BindingCookieMissing
                    : OpenIdConnectAuthFailureReason.BindingCookieMismatch);
            }

            if (!string.Equals(flow.CallerBinding, expectedCallerBinding, StringComparison.Ordinal))
            {
                return OpenIdConnectIdTokenValidationResult.Invalid(OpenIdConnectAuthFailureReason.CallerBindingMismatch);
            }

            // Before anything goes to a provider: a response at another redirect URI may come from another provider, and
            // its code must not reach this flow's token endpoint.
            if (!string.Equals(response.RedirectUri, flow.RedirectUri, StringComparison.Ordinal))
            {
                return OpenIdConnectIdTokenValidationResult.Invalid(OpenIdConnectAuthFailureReason.RedirectUriMismatch);
            }

            if (string.IsNullOrEmpty(response.Code))
            {
                return OpenIdConnectIdTokenValidationResult.Invalid(OpenIdConnectAuthFailureReason.CodeRedemptionFailed);
            }

            OpenIdConnectProvider? provider = await resolver.FindProviderAsync(flow.ProviderKey, cancellationToken);
            if (provider == null)
            {
                return OpenIdConnectIdTokenValidationResult.Invalid(OpenIdConnectAuthFailureReason.UnknownProvider);
            }

            // A template's metadata address and tenant claim are not compared: only provider package code builds a
            // template, never a resolver's runtime data, and a fixed issuer's metadata address follows from its value.
            if (!string.Equals(provider.Issuer.Value, flow.Issuer, StringComparison.Ordinal)
                || !string.Equals(provider.ClientId, flow.ClientId, StringComparison.Ordinal))
            {
                return OpenIdConnectIdTokenValidationResult.Invalid(OpenIdConnectAuthFailureReason.ProviderChanged);
            }

            OpenIdConnectConfiguration configuration = await _discovery.GetAsync(provider, cancellationToken);
            bool isTemplate = provider.Issuer.IsTemplate;

            // RFC 9207. A template issuer is known only from the token, so its iss is compared once the token validated.
            if (response.Issuer == null && configuration.AuthorizationResponseIssParameterSupported)
            {
                return OpenIdConnectIdTokenValidationResult.Invalid(OpenIdConnectAuthFailureReason.IssuerParameterMissing);
            }

            if (response.Issuer != null && !isTemplate && !string.Equals(response.Issuer, provider.Issuer.Value, StringComparison.Ordinal))
            {
                return OpenIdConnectIdTokenValidationResult.Invalid(OpenIdConnectAuthFailureReason.IssuerParameterMismatch);
            }

            string? idToken = await _tokenEndpointClient.RedeemCodeAsync(provider, configuration.TokenEndpoint, response.Code, flow.RedirectUri, flow.CodeVerifier, cancellationToken);
            if (idToken == null)
            {
                return OpenIdConnectIdTokenValidationResult.Invalid(OpenIdConnectAuthFailureReason.CodeRedemptionFailed);
            }

            OpenIdConnectIdTokenValidationResult validation = await _idTokenValidator.ValidateAsync(flow.ProviderKey, provider, configuration, idToken, flow.Nonce, cancellationToken);
            if (!validation.IsValid)
            {
                return validation;
            }

            // An auth_time ahead of the clock is no sign-in that happened: a malformed token, filed with its other
            // malformed times, with no account.
            if (ExternalSignInFreshness.IsAheadOfClock(validation.UserInfo.AuthenticationTime, _timeProvider))
            {
                return OpenIdConnectIdTokenValidationResult.Invalid(OpenIdConnectAuthFailureReason.InvalidToken);
            }

            if (response.Issuer != null && isTemplate && !string.Equals(response.Issuer, validation.UserInfo.Identity.Issuer, StringComparison.Ordinal))
            {
                return OpenIdConnectIdTokenValidationResult.Invalid(OpenIdConnectAuthFailureReason.IssuerParameterMismatch);
            }

            return validation;
        }

        private bool IsExpired(OpenIdConnectState flow)
        {
            return _timeProvider.GetUtcNow().ToUnixTimeSeconds() >= flow.ExpiresAtUnixSeconds;
        }

        /// <summary>
        /// The account and claim rules a genuine token must also meet, the first broken one reported: the flow's expected
        /// identity, its accepted <c>acr</c> and <c>amr</c> values, and its required claim values. Its freshness is
        /// <see cref="ExternalSignInFreshness"/>'s.
        /// </summary>
        private static OpenIdConnectAuthFailureReason? CheckFlowRules(OpenIdConnectUserInfo userInfo, OpenIdConnectState flow)
        {
            // The whole identity: with a multi-tenant provider the issuer names the tenant, so it is part of the account.
            if (flow.ExpectedIdentity is OpenIdConnectIdentity expected && userInfo.Identity != expected)
            {
                return OpenIdConnectAuthFailureReason.IdentityMismatch;
            }

            if (flow.AcceptedAcrValues != null)
            {
                if (userInfo.AuthenticationContextClass == null)
                {
                    return OpenIdConnectAuthFailureReason.MissingAcr;
                }

                if (!flow.AcceptedAcrValues.Contains(userInfo.AuthenticationContextClass, StringComparer.Ordinal))
                {
                    return OpenIdConnectAuthFailureReason.AcrNotAccepted;
                }
            }

            if (flow.AcceptedAmrValues != null)
            {
                if (userInfo.AuthenticationMethods.Count == 0)
                {
                    return OpenIdConnectAuthFailureReason.MissingAmr;
                }

                if (!userInfo.AuthenticationMethods.Intersect(flow.AcceptedAmrValues, StringComparer.Ordinal).Any())
                {
                    return OpenIdConnectAuthFailureReason.AmrNotAccepted;
                }
            }

            foreach (KeyValuePair<string, string> required in flow.RequiredClaimValues ?? NoRequiredClaims)
            {
                // The token's claims hold an array claim as one claim per element, so "equals or, as an array, holds".
                IReadOnlyList<string> values = userInfo.GetClaimValues(required.Key);
                if (values.Count == 0)
                {
                    return OpenIdConnectAuthFailureReason.MissingRequiredClaim;
                }

                if (!values.Contains(required.Value, StringComparer.Ordinal))
                {
                    return OpenIdConnectAuthFailureReason.RequiredClaimMismatch;
                }
            }

            return null;
        }

        /// <summary>
        /// The refusal for a freshness failure, or null for none.
        /// </summary>
        private static OpenIdConnectAuthFailureReason? ToRefusal(ExternalSignInFreshnessFailure? freshness)
        {
            return freshness switch
            {
                null => null,
                ExternalSignInFreshnessFailure.MissingForMaxAge => OpenIdConnectAuthFailureReason.MissingAuthTime,
                ExternalSignInFreshnessFailure.Stale => OpenIdConnectAuthFailureReason.StaleAuthTime,
                ExternalSignInFreshnessFailure.MissingForForcedAuthentication => OpenIdConnectAuthFailureReason.ForcedAuthenticationMissingAuthTime,
                ExternalSignInFreshnessFailure.BeforeBegin => OpenIdConnectAuthFailureReason.ForcedAuthenticationBeforeBegin,
                _ => throw new ArgumentOutOfRangeException(nameof(freshness), freshness, "The freshness failure has no refusal."),
            };
        }

        /// <summary>
        /// The freshness rule the flow was begun with.
        /// </summary>
        private ExternalSignInFreshness ReadFreshness(OpenIdConnectState flow)
        {
            return new ExternalSignInFreshness
            {
                BeganAt = DateTimeOffset.FromUnixTimeSeconds(flow.BeganAtUnixSeconds),
                ForcesAuthentication = flow.ForcesAuthentication,
                ForcedAuthenticationAllowance = _forcedAuthenticationAllowance,
                MaxAge = flow.MaxAuthenticationAgeSeconds is long maxAgeSeconds ? TimeSpan.FromSeconds(maxAgeSeconds) : null,
            };
        }

        private static void ValidateBegin(OpenIdConnectProvider provider, OpenIdConnectAuthBeginRequest request, bool requireProviderKeySegment)
        {
            List<string> errors = new List<string>();

            if (request.RedirectUri == null || !provider.RedirectUris.Contains(request.RedirectUri, StringComparer.Ordinal))
            {
                errors.Add($"The redirect URI '{request.RedirectUri}' is not one of the provider's {nameof(OpenIdConnectProvider.RedirectUris)}.");
            }

            if (requireProviderKeySegment)
            {
                AddProviderKeySegmentError(errors, request.RedirectUri, request.ProviderKey);
            }

            if (request.CallerBinding == null)
            {
                errors.Add($"{nameof(OpenIdConnectAuthBeginRequest.CallerBinding)} must not be null.");
            }

            if (request.Prompt is OpenIdConnectPrompt prompt && !Enum.IsDefined(prompt))
            {
                errors.Add($"{nameof(OpenIdConnectAuthBeginRequest.Prompt)} {(int)prompt} is not an {nameof(OpenIdConnectPrompt)} member.");
            }

            // prompt=none allows no interaction, so it cannot carry login (OpenID Connect Core 3.1.2.1).
            if (request.ForceAuthentication && request.Prompt == OpenIdConnectPrompt.None)
            {
                errors.Add($"{nameof(OpenIdConnectAuthBeginRequest.ForceAuthentication)} cannot be combined with {nameof(OpenIdConnectAuthBeginRequest.Prompt)} {nameof(OpenIdConnectPrompt.None)}, which allows no sign-in.");
            }

            if (request.Nonce != null && string.IsNullOrWhiteSpace(request.Nonce))
            {
                errors.Add($"{nameof(OpenIdConnectAuthBeginRequest.Nonce)} must be null or non-blank.");
            }

            if (request.MaxAuthenticationAge is TimeSpan maxAge && maxAge < TimeSpan.FromSeconds(1))
            {
                errors.Add($"{nameof(OpenIdConnectAuthBeginRequest.MaxAuthenticationAge)} must be at least one second; got {maxAge}.");
            }

            AddValueListErrors(errors, request.AcceptedAcrValues, nameof(OpenIdConnectAuthBeginRequest.AcceptedAcrValues));
            AddValueListErrors(errors, request.AcceptedAmrValues, nameof(OpenIdConnectAuthBeginRequest.AcceptedAmrValues));

            if (request.ExpectedIdentity is OpenIdConnectIdentity expected && !provider.Issuer.CanIssueAs(expected.Issuer))
            {
                errors.Add($"{nameof(OpenIdConnectAuthBeginRequest.ExpectedIdentity)}'s issuer '{expected.Issuer}' cannot be the provider's issuer '{provider.Issuer}', so no sign-in could pass.");
            }

            foreach (KeyValuePair<string, string> claim in request.RequiredClaimValues ?? NoRequiredClaims)
            {
                if (string.IsNullOrWhiteSpace(claim.Key) || ReservedClaimRequests.Contains(claim.Key) || string.IsNullOrWhiteSpace(claim.Value))
                {
                    errors.Add($"The required claim '{claim.Key}' = '{claim.Value}' must have a non-blank name and value, and not be one of {string.Join(", ", ReservedClaimRequests)}, which the request's other rules ask for.");
                }
            }

            if (errors.Count > 0)
            {
                throw new ArgumentException($"Invalid {nameof(OpenIdConnectAuthBeginRequest)}:\n{string.Join("\n", errors)}", nameof(request));
            }
        }

        /// <summary>
        /// Adds the error for a redirect URI with no whole path segment, percent-decoded, equal to the provider key, so key
        /// <c>a</c> never matches <c>/ab/</c>.
        /// </summary>
        /// <remarks>
        /// Any segment: it catches a redirect URI copied from another provider, the mistake it is for. A URI written with
        /// two providers' keys passes for both; the flow cannot list the application's providers to refuse that, so the
        /// documentation asks for each provider's own key alone.
        /// </remarks>
        private static void AddProviderKeySegmentError(List<string> errors, string? redirectUri, string providerKey)
        {
            // The rule a provider's redirect URIs follow; a bare Uri.TryCreate would take a rooted path for a file URI on
            // Linux and match its segments.
            if (!SecureBrowserAddress.TryParse(redirectUri, out Uri? uri))
            {
                errors.Add($"The redirect URI '{redirectUri}' is not an absolute https URL (or http on a loopback host), so it has no path segment equal to the provider key '{providerKey}'.");
                return;
            }

            if (!uri.AbsolutePath.Split('/').Any(segment => string.Equals(Uri.UnescapeDataString(segment), providerKey, StringComparison.Ordinal)))
            {
                errors.Add($"The redirect URI '{redirectUri}' has no path segment equal to the provider key '{providerKey}'. Give every provider redirect URIs of its own, with its key as a path segment, so a redirect URI copied from another provider is refused.");
            }
        }

        private static void AddValueListErrors(List<string> errors, IReadOnlyList<string>? values, string name)
        {
            if (values != null && (values.Count == 0 || values.Any(string.IsNullOrWhiteSpace)))
            {
                errors.Add($"{name} must be null, or hold at least one value and no blank one.");
            }
        }

        /// <summary>
        /// The OIDC <c>claims</c> request for the flow's rules: <c>auth_time</c> when a rule reads it (a max age or a
        /// forced authentication), <c>acr</c> with the accepted values, <c>amr</c>, and each required claim with its value. Null
        /// when there is nothing to ask for.
        /// </summary>
        private static string? CreateClaimsRequest(OpenIdConnectAuthBeginRequest request, bool asksForAuthTime)
        {
            JsonObject idTokenClaims = new JsonObject();

            if (asksForAuthTime)
            {
                idTokenClaims["auth_time"] = new JsonObject { ["essential"] = true };
            }

            if (request.AcceptedAcrValues != null)
            {
                idTokenClaims["acr"] = new JsonObject
                {
                    ["essential"] = true,
                    ["values"] = new JsonArray(request.AcceptedAcrValues.Select(value => (JsonNode?)JsonValue.Create(value)).ToArray()),
                };
            }

            if (request.AcceptedAmrValues != null)
            {
                idTokenClaims["amr"] = new JsonObject { ["essential"] = true };
            }

            foreach (KeyValuePair<string, string> claim in request.RequiredClaimValues ?? NoRequiredClaims)
            {
                idTokenClaims[claim.Key] = new JsonObject { ["essential"] = true, ["value"] = claim.Value };
            }

            return idTokenClaims.Count == 0 ? null : new JsonObject { ["id_token"] = idTokenClaims }.ToJsonString();
        }

        /// <summary>
        /// The <c>prompt</c> to send: <c>login</c> for a forced authentication, then the request's prompt, space-separated
        /// as OpenID Connect Core 3.1.2.1 allows. Null when there is neither.
        /// </summary>
        private static string? CreatePrompt(OpenIdConnectAuthBeginRequest request)
        {
            List<string> values = new List<string>();
            if (request.ForceAuthentication)
            {
                values.Add("login");
            }

            if (request.Prompt is OpenIdConnectPrompt prompt)
            {
                values.Add(ToParameterValue(prompt));
            }

            return values.Count == 0 ? null : string.Join(' ', values);
        }

        private static string ToParameterValue(OpenIdConnectPrompt prompt)
        {
            return prompt switch
            {
                OpenIdConnectPrompt.None => "none",
                OpenIdConnectPrompt.Consent => "consent",
                OpenIdConnectPrompt.SelectAccount => "select_account",
                // ValidateBegin refuses an undefined member before anything is issued.
                _ => throw new UnreachableException($"Unhandled {nameof(OpenIdConnectPrompt)} {prompt}."),
            };
        }
    }
}
