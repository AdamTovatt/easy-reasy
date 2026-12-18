using System.Net;
using System.Net.Http.Headers;
using System.Runtime.ExceptionServices;

namespace EasyReasy.Auth.Client
{
    /// <summary>
    /// An HTTP client that automatically handles authentication using API keys or username/password.
    /// </summary>
    public class AuthorizedHttpClient : IDisposable
    {
        /// <summary>
        /// The type of authentication being used.
        /// </summary>
        public enum AuthType
        {
            /// <summary>
            /// API key authentication.
            /// </summary>
            ApiKey,

            /// <summary>
            /// Username/password authentication.
            /// </summary>
            UsernamePassword,

            /// <summary>
            /// Pre-authorized with an existing token and optional refresh token.
            /// </summary>
            PreAuthorized
        }

        private readonly HttpClient _httpClient;

        /// <summary>
        /// The credentials to re-authenticate with, or <c>null</c> when the client was constructed
        /// pre-authorized and so has none.
        /// </summary>
        private readonly IAuthCredentials? _credentials;

        private readonly string _refreshEndpoint;
        private readonly string _logoutEndpoint;
        private readonly Action<AuthResponse>? _onAuthResponseChanged;
        private readonly SemaphoreSlim _authLock = new SemaphoreSlim(1, 1);
        private string? _refreshToken;
        private DateTime? _tokenExpiresAt;
        private bool _isAuthorized;
        private bool _disposed;

        /// <summary>
        /// The number of authorization attempts that have finished, successfully or not. Written under
        /// <see cref="_authLock"/>; read before waiting for it, to tell whether an attempt finished meanwhile.
        /// </summary>
        private long _completedAttempts;

        /// <summary>
        /// The failure of the most recent authorization attempt, or <c>null</c> when it succeeded or was cancelled
        /// by its own caller. Only read and written under <see cref="_authLock"/>.
        /// </summary>
        private ExceptionDispatchInfo? _lastAttemptFailure;

        /// <summary>
        /// Initializes a new instance of the <see cref="AuthorizedHttpClient"/> class with API key authentication.
        /// </summary>
        /// <param name="httpClient">The HTTP client to use for requests.</param>
        /// <param name="apiKey">The API key for authentication.</param>
        /// <param name="authEndpoint">The authentication endpoint path, relative to the client's base address. If not specified, defaults to "api/auth/apikey".</param>
        /// <param name="refreshEndpoint">The refresh token endpoint path, relative to the client's base address. If not specified, defaults to "api/auth/refresh".</param>
        /// <param name="logoutEndpoint">The logout endpoint path, relative to the client's base address. If not specified, defaults to "api/auth/logout".</param>
        /// <param name="onAuthResponseChanged">An optional callback invoked whenever the auth state changes (initial auth, token refresh, or re-auth).</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="httpClient"/> or <paramref name="apiKey"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException">
        /// Thrown when <paramref name="apiKey"/> is empty. An empty credential carries nothing to authenticate
        /// with, so it is refused here rather than sent. A whitespace-only credential is a value you supplied and
        /// is sent as given — the client does not decide what the server will accept.
        /// </exception>
        public AuthorizedHttpClient(
            HttpClient httpClient,
            string apiKey,
            string? authEndpoint = null,
            string? refreshEndpoint = null,
            string? logoutEndpoint = null,
            Action<AuthResponse>? onAuthResponseChanged = null)
        {
            ArgumentNullException.ThrowIfNull(httpClient);
            ArgumentException.ThrowIfNullOrEmpty(apiKey);

            _httpClient = httpClient;
            NormalizeBaseAddress(_httpClient);
            _credentials = new ApiKeyCredentials(apiKey, authEndpoint ?? "api/auth/apikey");
            _refreshEndpoint = refreshEndpoint ?? "api/auth/refresh";
            _logoutEndpoint = logoutEndpoint ?? "api/auth/logout";
            _onAuthResponseChanged = onAuthResponseChanged;
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="AuthorizedHttpClient"/> class with username/password authentication.
        /// </summary>
        /// <param name="httpClient">The HTTP client to use for requests.</param>
        /// <param name="username">The username or email address that identifies the user.</param>
        /// <param name="password">The password for authentication.</param>
        /// <param name="authEndpoint">The authentication endpoint path, relative to the client's base address. If not specified, defaults to "api/auth/login".</param>
        /// <param name="refreshEndpoint">The refresh token endpoint path, relative to the client's base address. If not specified, defaults to "api/auth/refresh".</param>
        /// <param name="logoutEndpoint">The logout endpoint path, relative to the client's base address. If not specified, defaults to "api/auth/logout".</param>
        /// <param name="onAuthResponseChanged">An optional callback invoked whenever the auth state changes (initial auth, token refresh, or re-auth).</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="httpClient"/>, <paramref name="username"/> or <paramref name="password"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException">
        /// Thrown when <paramref name="username"/> or <paramref name="password"/> is empty. An empty credential
        /// carries nothing to authenticate with, so it is refused here rather than sent. A whitespace-only
        /// credential is a value you supplied and is sent as given — the client does not decide what the server
        /// will accept. When both are empty the exception names <paramref name="username"/>, the first checked.
        /// </exception>
        public AuthorizedHttpClient(
            HttpClient httpClient,
            string username,
            string password,
            string? authEndpoint = null,
            string? refreshEndpoint = null,
            string? logoutEndpoint = null,
            Action<AuthResponse>? onAuthResponseChanged = null)
        {
            ArgumentNullException.ThrowIfNull(httpClient);
            ArgumentException.ThrowIfNullOrEmpty(username);
            ArgumentException.ThrowIfNullOrEmpty(password);

            _httpClient = httpClient;
            NormalizeBaseAddress(_httpClient);
            _credentials = new UsernamePasswordCredentials(username, password, authEndpoint ?? "api/auth/login");
            _refreshEndpoint = refreshEndpoint ?? "api/auth/refresh";
            _logoutEndpoint = logoutEndpoint ?? "api/auth/logout";
            _onAuthResponseChanged = onAuthResponseChanged;
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="AuthorizedHttpClient"/> class with an existing token.
        /// This is useful when the token and refresh token have been persisted from a previous session.
        /// </summary>
        /// <param name="httpClient">The HTTP client to use for requests.</param>
        /// <param name="authResponse">The authentication response containing the token, expiration, and optional refresh token.</param>
        /// <param name="refreshEndpoint">The refresh token endpoint path, relative to the client's base address. If not specified, defaults to "api/auth/refresh".</param>
        /// <param name="logoutEndpoint">The logout endpoint path, relative to the client's base address. If not specified, defaults to "api/auth/logout".</param>
        /// <param name="onAuthResponseChanged">An optional callback invoked whenever the auth state changes (initial auth, token refresh, or re-auth).</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="httpClient"/> or <paramref name="authResponse"/> is <c>null</c>.</exception>
        /// <exception cref="FormatException">
        /// Thrown when <paramref name="authResponse"/> carries an expiry that is not a date and time. One read from
        /// a server cannot be in that state, so this is about a persisted or hand-built value:
        /// <see cref="AuthResponse.FromJson"/> is what rejects a persisted one, and it throws
        /// <see cref="ArgumentException"/> where it does.
        /// </exception>
        public AuthorizedHttpClient(
            HttpClient httpClient,
            AuthResponse authResponse,
            string? refreshEndpoint = null,
            string? logoutEndpoint = null,
            Action<AuthResponse>? onAuthResponseChanged = null)
        {
            ArgumentNullException.ThrowIfNull(httpClient);
            ArgumentNullException.ThrowIfNull(authResponse);

            _httpClient = httpClient;
            NormalizeBaseAddress(_httpClient);
            _refreshEndpoint = refreshEndpoint ?? "api/auth/refresh";
            _logoutEndpoint = logoutEndpoint ?? "api/auth/logout";
            _onAuthResponseChanged = onAuthResponseChanged;

            ApplyAuthResponse(authResponse);
        }

        /// <summary>
        /// Gets the underlying HTTP client.
        /// </summary>
        public HttpClient HttpClient => _httpClient;

        /// <summary>
        /// Gets the type of authentication being used.
        /// </summary>
        public AuthType AuthenticationType => _credentials?.Type ?? AuthType.PreAuthorized;

        /// <summary>
        /// Gets or sets the optional client identifier associated with the API key.
        /// Only used when <see cref="AuthenticationType"/> is <see cref="AuthType.ApiKey"/>.
        /// </summary>
        public string? ClientId { get; set; }

        /// <summary>
        /// Creates a new HttpClient with the specified base address.
        /// </summary>
        /// <param name="baseAddress">The base address for the HTTP client.</param>
        /// <returns>A new HttpClient instance with the specified base address.</returns>
        public static HttpClient CreateHttpClient(string baseAddress)
        {
            HttpClient httpClient = new HttpClient();
            httpClient.BaseAddress = new Uri(baseAddress);
            return httpClient;
        }

        /// <summary>
        /// Ensures the client is authorized and the token is not expired.
        /// </summary>
        /// <remarks>
        /// Concurrent calls make one authorization attempt between them. When that attempt fails, a call that was
        /// waiting for it and still needs a token throws that attempt's exception instead of sending the request
        /// again; a call that starts after the failed attempt finished makes a new attempt. An attempt cancelled
        /// through its own caller's token is not shared. The send methods authorize through this method, and
        /// through <see cref="ForceAuthorizeAsync"/> when the server answers <c>401</c>.
        /// </remarks>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <exception cref="SignInRefusedException">
        /// Thrown when the sign-in endpoint refuses the credentials; which statuses are refusals is stated there.
        /// The body it answered with is carried in the message, redacted and capped the way
        /// <see cref="InvalidAuthResponseException.BodySnippet"/> is.
        /// </exception>
        /// <exception cref="HttpRequestException">
        /// Thrown when the server fails rather than refuses — the sign-in endpoint, or the refresh endpoint of a
        /// client constructed pre-authorized, answering with an unsuccessful status that is not a refusal as
        /// <see cref="SignInRefusedException"/> defines one — or when the request fails at the network level.
        /// Every unsuccessful status this client throws as an <see cref="HttpRequestException"/> carries
        /// <see cref="HttpRequestException.StatusCode"/>, and a transport failure leaves it <c>null</c>. After a
        /// refresh that failed either way, the refresh token is kept, so the call can be retried.
        /// </exception>
        /// <exception cref="SessionNotRenewableException">
        /// Thrown when the client was constructed pre-authorized and needs a new token with no refresh token left
        /// to redeem — after expiry, <see cref="LogoutAsync"/> or <see cref="ForceReauthorizeAsync"/> — or with one
        /// the server refused, so there are no credentials to re-authenticate with. After a refusal,
        /// <see cref="Exception.InnerException"/> is the server's answer as an <see cref="HttpRequestException"/>
        /// with its status set.
        /// </exception>
        /// <exception cref="InvalidAuthResponseException">
        /// Thrown when the auth or refresh endpoint answers successfully with a body that is not an
        /// <see cref="AuthResponse"/> — most often because the base address is not an auth server.
        /// </exception>
        public async Task EnsureAuthorizedAsync(CancellationToken cancellationToken = default)
        {
            // Quick check before acquiring the lock
            if (_isAuthorized && !IsTokenExpired())
            {
                return;
            }

            await AuthorizeUnderLockAsync(AuthorizationRequest.EnsureValidToken, cancellationToken);
        }

        /// <summary>
        /// Authorizes again even though the client's token looks valid, unless another call's authorization
        /// finished while this one waited. This is useful when the server rejects a token that the client thinks
        /// is still valid.
        /// </summary>
        /// <remarks>
        /// A call that waited while another authorization attempt finished does not make its own: it returns when
        /// that attempt succeeded, since the token it got is newer than the one the server rejected, and throws
        /// that attempt's exception when it failed. An attempt its own caller cancelled does not count as finished.
        /// On a client constructed pre-authorized, the refresh token is redeemed first. See
        /// <see cref="EnsureAuthorizedAsync"/> for the sharing rule.
        /// </remarks>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <exception cref="AuthClientException">Thrown as on <see cref="EnsureAuthorizedAsync"/>, which lists everything authorizing can throw.</exception>
        /// <exception cref="HttpRequestException">Thrown as on <see cref="EnsureAuthorizedAsync"/>.</exception>
        public async Task ForceAuthorizeAsync(CancellationToken cancellationToken = default)
        {
            await AuthorizeUnderLockAsync(AuthorizationRequest.Force, cancellationToken);
        }

        /// <summary>
        /// Clears the current authorization state and forces a fresh authorization.
        /// This is useful when you want to ensure a completely fresh authentication flow.
        /// </summary>
        /// <remarks>
        /// Always clears and makes its own attempt, even when another attempt finished while it waited; its own
        /// failure is shared with the calls waiting behind it, as described on <see cref="EnsureAuthorizedAsync"/>.
        /// </remarks>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <exception cref="AuthClientException">Thrown as on <see cref="EnsureAuthorizedAsync"/>, which lists everything authorizing can throw.</exception>
        /// <exception cref="HttpRequestException">Thrown as on <see cref="EnsureAuthorizedAsync"/>.</exception>
        public async Task ForceReauthorizeAsync(CancellationToken cancellationToken = default)
        {
            await AuthorizeUnderLockAsync(AuthorizationRequest.Reauthorize, cancellationToken);
        }

        /// <summary>
        /// Which public method is authorizing, each with its own rule for an attempt that finished while it
        /// waited for <see cref="_authLock"/>.
        /// </summary>
        private enum AuthorizationRequest
        {
            /// <summary>
            /// <see cref="EnsureAuthorizedAsync"/>: returns when a valid token is already there; otherwise throws a
            /// failure it waited behind, or makes its own attempt.
            /// </summary>
            EnsureValidToken,

            /// <summary>
            /// <see cref="ForceAuthorizeAsync"/>: takes the outcome of an attempt it waited behind — returns after a
            /// success, throws after a failure — or makes its own attempt when none finished.
            /// </summary>
            Force,

            /// <summary>
            /// <see cref="ForceReauthorizeAsync"/>: always clears local state and makes its own attempt.
            /// </summary>
            Reauthorize,
        }

        /// <summary>
        /// Takes <see cref="_authLock"/> and, unless <paramref name="request"/>'s rule settles the call first, makes
        /// one authorization attempt and records how it ended for the calls waiting behind it. The public rule is
        /// on <see cref="EnsureAuthorizedAsync"/>.
        /// </summary>
        /// <remarks>
        /// <see cref="_completedAttempts"/> is read before waiting, so a changed count under the lock means an
        /// attempt finished while this call waited, and <see cref="_lastAttemptFailure"/> says how it ended. A call
        /// that starts after an attempt has finished reads a count that already includes it, so it is never handed
        /// that attempt's failure. An attempt its own caller cancelled is neither counted nor recorded: it says
        /// nothing about whether another caller's attempt would succeed, and counting it would read as a success to
        /// a waiting <see cref="ForceAuthorizeAsync"/>, which would then return without a token. An
        /// <see cref="HttpClient"/> timeout, which also surfaces as a cancellation, is a failure like any other.
        /// </remarks>
        /// <param name="request">Which public method is authorizing.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        private async Task AuthorizeUnderLockAsync(AuthorizationRequest request, CancellationToken cancellationToken)
        {
            long attemptsBeforeWaiting = Interlocked.Read(ref _completedAttempts);

            await _authLock.WaitAsync(cancellationToken);
            try
            {
                bool attemptFinishedWhileWaiting = _completedAttempts != attemptsBeforeWaiting;

                switch (request)
                {
                    case AuthorizationRequest.EnsureValidToken:
                        if (_isAuthorized && !IsTokenExpired())
                        {
                            return;
                        }

                        if (attemptFinishedWhileWaiting)
                        {
                            _lastAttemptFailure?.Throw();
                        }

                        break;

                    case AuthorizationRequest.Force:
                        if (attemptFinishedWhileWaiting)
                        {
                            _lastAttemptFailure?.Throw();
                            return;
                        }

                        break;

                    case AuthorizationRequest.Reauthorize:
                        ClearLocalAuthState();
                        break;
                }

                try
                {
                    await AuthorizeAsync(cancellationToken);
                    _lastAttemptFailure = null;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    _lastAttemptFailure = ExceptionDispatchInfo.Capture(exception);
                    Interlocked.Increment(ref _completedAttempts);
                    throw;
                }

                Interlocked.Increment(ref _completedAttempts);
            }
            finally
            {
                _authLock.Release();
            }
        }

        /// <summary>
        /// Resets every field and header that represents "the client is authenticated"
        /// back to the unauthenticated defaults. Must only be called while holding
        /// <see cref="_authLock"/>.
        /// </summary>
        private void ClearLocalAuthState()
        {
            _isAuthorized = false;
            _tokenExpiresAt = null;
            _refreshToken = null;
            _httpClient.DefaultRequestHeaders.Authorization = null;
        }

        /// <summary>
        /// Logs out by posting the current refresh token to the logout endpoint, then clears
        /// all local authorization state. The server call is best-effort — HTTP failures
        /// (non-success status codes, transient network errors) do not prevent the local state
        /// from being cleared.
        /// </summary>
        /// <remarks>
        /// Cancellation semantics:
        /// <list type="bullet">
        /// <item><description>If cancellation fires <em>after</em> the logout sequence begins (i.e. during the HTTP call), local state is cleared before the <see cref="OperationCanceledException"/> propagates.</description></item>
        /// <item><description>If cancellation fires <em>before</em> the logout sequence begins (e.g. while awaiting the internal synchronization lock during a concurrent operation), the call is aborted with no side effects — client state is unchanged.</description></item>
        /// </list>
        /// </remarks>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async Task LogoutAsync(CancellationToken cancellationToken = default)
        {
            await _authLock.WaitAsync(cancellationToken);
            try
            {
                try
                {
                    if (_refreshToken != null)
                    {
                        LogoutRequest logoutRequest = new LogoutRequest(_refreshToken);

                        // Posted the same way as the other auth endpoints, and the answer disposed without being
                        // read: logout is best-effort and its body carries nothing this client acts on, but the
                        // connection is the caller's HttpClient's and has to be given back.
                        using HttpResponseMessage response = await PostAuthRequestAsync(_logoutEndpoint, logoutRequest.ToJson(), cancellationToken);
                    }
                }
                catch (HttpRequestException)
                {
                    // Logout is best-effort: a transient network error or non-success response
                    // must not block the caller from ending up unauthenticated locally. The
                    // server-side family invalidation will be retried implicitly the next time
                    // the (now-discarded) refresh token is replayed.
                }
                finally
                {
                    // Always clear state — even if the server call was cancelled or failed —
                    // so that the client ends up unauthenticated once the logout sequence begins.
                    ClearLocalAuthState();
                }
            }
            finally
            {
                _authLock.Release();
            }
        }

        /// <summary>
        /// Checks if the current token is expired.
        /// </summary>
        /// <returns>True if the token is expired or will expire within 5 minutes; otherwise, false.</returns>
        private bool IsTokenExpired()
        {
            if (!_tokenExpiresAt.HasValue)
                return true;

            // Consider token expired if it expires within 5 minutes
            return _tokenExpiresAt.Value <= DateTime.UtcNow.AddMinutes(5);
        }

        /// <summary>
        /// Authorizes the client using the configured authentication method and obtains a JWT token.
        /// If a refresh token is available, attempts to refresh first before falling back to full re-authentication.
        /// </summary>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <exception cref="SignInRefusedException">
        /// Thrown when the sign-in endpoint refuses the credentials.
        /// </exception>
        /// <exception cref="HttpRequestException">
        /// Thrown, with <see cref="HttpRequestException.StatusCode"/> set, when the sign-in endpoint answers with
        /// an unsuccessful status that is not a refusal, or when a client without credentials has its refresh
        /// answered that way.
        /// </exception>
        /// <exception cref="SessionNotRenewableException">
        /// Thrown when the client was constructed pre-authorized and its token has expired with no refresh token
        /// left to redeem, or with one the server refused, so there are no credentials to re-authenticate with.
        /// After a refusal, <see cref="Exception.InnerException"/> is the server's answer.
        /// </exception>
        /// <exception cref="InvalidAuthResponseException">
        /// Thrown when the auth or refresh endpoint answers successfully with a body that is not an
        /// <see cref="AuthResponse"/> — most often because the base address is not an auth server.
        /// </exception>
        private async Task AuthorizeAsync(CancellationToken cancellationToken = default)
        {
            HttpRequestException? refreshServerFailure = null;
            HttpRequestException? refreshRefusal = null;
            string? refreshRefusalReason = null;

            // Try refresh token first if available
            if (_refreshToken != null)
            {
                RefreshAttempt attempt = await TryRefreshTokenAsync(cancellationToken);
                if (attempt.IsRenewed)
                {
                    return;
                }

                refreshServerFailure = attempt.ServerFailure;
                refreshRefusal = attempt.Refusal;
                refreshRefusalReason = attempt.RefusalReason;
            }

            if (_credentials == null)
            {
                // A refresh the server failed rather than refused kept its token, so the session is not spent:
                // report the server's answer, not a session that needs signing in to again.
                if (refreshServerFailure != null)
                {
                    throw refreshServerFailure;
                }

                if (refreshRefusal is { StatusCode: HttpStatusCode refusalStatus })
                {
                    string reasonSuffix = refreshRefusalReason is null ? "" : $", reason {refreshRefusalReason}";
                    throw new SessionNotRenewableException(
                        "The session cannot be renewed: the refresh endpoint refused the refresh token with " +
                        $"{HttpStatusText.Describe(refusalStatus)}{reasonSuffix}. Sign in again with credentials.",
                        refreshRefusalReason,
                        refreshRefusal);
                }

                throw new SessionNotRenewableException(
                    "The session cannot be renewed: the client needs a new token and holds neither credentials nor a " +
                    "refresh token. Sign in again with credentials.");
            }

            string json = _credentials.CreateAuthRequestJson(ClientId);

            using HttpResponseMessage response = await PostAuthRequestAsync(_credentials.AuthEndpoint, json, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                string errorSnippet = ResponseBodySnippet.Create(await ResponseBodyReader.ReadAsync(response, cancellationToken));

                if (IsRefusalStatus(response.StatusCode))
                {
                    throw SignInRefusedException.FromResponse(response, errorSnippet);
                }

                throw CreateUnsuccessfulStatusException("Sign-in", response, errorSnippet);
            }

            string responseJson = await ResponseBodyReader.ReadAsync(response, cancellationToken);
            AuthResponse authResponse = ParseAuthResponse(response, responseJson);

            ApplyAuthResponse(authResponse);
        }

        /// <summary>
        /// Posts a request to an auth endpoint.
        /// </summary>
        /// <remarks>
        /// Sent with <see cref="HttpCompletionOption.ResponseHeadersRead"/> so that the answer is not held in
        /// memory before this client has decided how much of it to read: the address may not be an auth server, and
        /// what it answers with is read under a cap by <see cref="ResponseBodyReader"/>.
        /// </remarks>
        /// <param name="endpoint">The endpoint path to post to, relative to the client's base address.</param>
        /// <param name="json">The JSON body to post.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The response, which the caller owns and must dispose.</returns>
        private async Task<HttpResponseMessage> PostAuthRequestAsync(string endpoint, string json, CancellationToken cancellationToken)
        {
            HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, endpoint)
            {
                Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json"),
            };

            return await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        }

        /// <summary>
        /// Reads an auth endpoint's body as an <see cref="AuthResponse"/>, turning a body that is not one into an
        /// <see cref="InvalidAuthResponseException"/> naming the endpoint that produced it.
        /// </summary>
        /// <remarks>
        /// Both the authentication and the refresh path parse through here, so the two cannot drift into describing
        /// a wrong host differently — and neither reports it as a bare deserialization failure, which names nothing
        /// a caller can act on.
        /// </remarks>
        /// <param name="response">The response the body was read from.</param>
        /// <param name="body">The body as it was read.</param>
        /// <returns>The parsed <see cref="AuthResponse"/>.</returns>
        /// <exception cref="InvalidAuthResponseException">Thrown when the body is not an <see cref="AuthResponse"/>.</exception>
        private static AuthResponse ParseAuthResponse(HttpResponseMessage response, string body)
        {
            try
            {
                return AuthResponse.FromJson(body);
            }
            catch (ArgumentException exception)
            {
                throw InvalidAuthResponseException.FromResponse(response, body, exception);
            }
        }

        /// <summary>
        /// Ensures the client's base address ends in a slash, so that the relative endpoint paths this class
        /// builds resolve beneath it rather than replacing its last path segment.
        /// </summary>
        /// <param name="httpClient">The client whose base address to normalize.</param>
        private static void NormalizeBaseAddress(HttpClient httpClient)
        {
            if (httpClient.BaseAddress?.ToString().LastOrDefault() is char lastCharacter && lastCharacter != '/')
            {
                httpClient.BaseAddress = new Uri(httpClient.BaseAddress.ToString() + "/");
            }
        }

        /// <summary>
        /// Attempts to refresh the access token using the stored refresh token.
        /// </summary>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>
        /// Whether the token was renewed and, when it was not, the server's answer: a server failure, which keeps
        /// the refresh token, or a refusal, which clears it.
        /// </returns>
        /// <exception cref="InvalidAuthResponseException">
        /// Thrown when the refresh endpoint answers successfully with a body that is not an <see cref="AuthResponse"/>.
        /// An unsuccessful status does not throw here; a success carrying something that is not an auth response is
        /// the endpoint not being one, which falling back to full re-authentication would only repeat against the
        /// same wrong address.
        /// </exception>
        private async Task<RefreshAttempt> TryRefreshTokenAsync(CancellationToken cancellationToken = default)
        {
            RefreshRequest refreshRequest = new RefreshRequest(_refreshToken!);

            using HttpResponseMessage response = await PostAuthRequestAsync(_refreshEndpoint, refreshRequest.ToJson(), cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                string errorBody = await ResponseBodyReader.ReadAsync(response, cancellationToken);
                HttpRequestException failure = CreateUnsuccessfulStatusException("Token refresh", response, ResponseBodySnippet.Create(errorBody));

                if (IsRefusalStatus(response.StatusCode))
                {
                    // Refused — clear the refresh token and fall back to full re-auth
                    _refreshToken = null;
                    return RefreshAttempt.Refused(failure, RefreshRefusalReason.Read(response, errorBody));
                }

                // The server did not judge the refresh token, so it may still be valid: keep it for the next attempt
                // rather than declare a session spent that a retry would renew.
                return RefreshAttempt.ServerFailed(failure);
            }

            string responseJson = await ResponseBodyReader.ReadAsync(response, cancellationToken);
            AuthResponse authResponse = ParseAuthResponse(response, responseJson);

            ApplyAuthResponse(authResponse);
            return RefreshAttempt.Renewed;
        }

        /// <summary>
        /// Builds the exception for an auth endpoint that answered with an unsuccessful status, carrying that status
        /// in <see cref="HttpRequestException.StatusCode"/> so a caller can tell an answer from a transport failure.
        /// </summary>
        /// <param name="operation">What failed, as the message's first words, such as <c>"Sign-in"</c>.</param>
        /// <param name="response">The unsuccessful response.</param>
        /// <param name="bodySnippet">The response body, already capped and redacted by <see cref="ResponseBodySnippet"/>.</param>
        /// <returns>The exception to throw or carry.</returns>
        private static HttpRequestException CreateUnsuccessfulStatusException(string operation, HttpResponseMessage response, string bodySnippet)
        {
            return new HttpRequestException(
                $"{operation} failed. Status: {HttpStatusText.Describe(response.StatusCode)}, Content: {bodySnippet}",
                inner: null,
                statusCode: response.StatusCode);
        }

        /// <summary>
        /// Whether an unsuccessful status is the server judging the request and refusing it: any <c>4xx</c> other
        /// than <c>408 Request Timeout</c> and <c>429 Too Many Requests</c>, which say the server could not answer
        /// now. Every other unsuccessful status, <c>5xx</c> above all, is the server failing rather than refusing,
        /// and retrying the same request later may succeed.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The one rule for both endpoints, and the one home of the rule <see cref="SignInRefusedException"/>
        /// documents: on sign-in it decides between that exception and <see cref="HttpRequestException"/>, and on
        /// refresh it decides whether the refresh token is cleared.
        /// </para>
        /// <para>
        /// A <c>3xx</c> the handler did not follow judged nothing about the credentials or the refresh token, so it
        /// is a failure, not a refusal, and a refresh answered that way keeps the token. The consequence is that a
        /// refresh endpoint that only ever redirects reports a server failure on every call instead of ending the
        /// session; the status on the <see cref="HttpRequestException"/> names the redirect.
        /// </para>
        /// <para>
        /// Public so that code running its own sign-in steps against an auth server judges their answers by this
        /// same rule rather than by a copy of it.
        /// </para>
        /// </remarks>
        /// <param name="statusCode">The unsuccessful status the server answered with.</param>
        /// <returns>
        /// <c>true</c> when the server refused the request; <c>false</c> for any status outside <c>4xx</c>,
        /// a success included, and for <c>408</c> and <c>429</c>.
        /// </returns>
        public static bool IsRefusalStatus(HttpStatusCode statusCode)
        {
            int code = (int)statusCode;
            return code >= 400 && code <= 499
                && statusCode != HttpStatusCode.RequestTimeout
                && statusCode != HttpStatusCode.TooManyRequests;
        }

        /// <summary>
        /// Applies an authentication response by setting the authorization header, token expiration, and refresh token.
        /// </summary>
        /// <param name="authResponse">The authentication response to apply.</param>
        /// <exception cref="FormatException">
        /// Thrown when the response's expiry is not a date and time. A response that came off the wire cannot be in
        /// that state — <see cref="AuthResponse.FromJson"/> rejects one, and the wrong host that sends one is
        /// reported as <see cref="InvalidAuthResponseException"/> — so this is reachable only from the
        /// pre-authorized constructor, with a value the caller built.
        /// </exception>
        private void ApplyAuthResponse(AuthResponse authResponse)
        {
            // Read before anything is set. This is the one part of applying a response that can fail, and failing
            // after the header is set would leave the caller's HttpClient holding a token from a response this
            // client went on to reject.
            DateTime expirationTime = authResponse.ExpirationTime;

            _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", authResponse.Token);
            _isAuthorized = true;
            _tokenExpiresAt = expirationTime;

            _refreshToken = authResponse.RefreshToken;

            try
            {
                _onAuthResponseChanged?.Invoke(authResponse);
            }
            catch
            {
                // Swallow exceptions from the callback to prevent breaking the auth flow.
            }
        }

        /// <summary>
        /// Sends an HTTP request and ensures authorization before sending.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Can throw another call's failed authorization attempt without sending anything; see
        /// <see cref="EnsureAuthorizedAsync"/>.
        /// </para>
        /// <para>
        /// When the server answers <c>401</c>, that response is disposed, the session is renewed once through
        /// <see cref="ForceAuthorizeAsync"/>, and a copy of <paramref name="request"/> is sent, since a request
        /// message cannot be sent twice. The copy carries the method, URI, version and version policy, and the
        /// headers and <see cref="HttpRequestMessage.Options"/> set on <paramref name="request"/> before it was
        /// sent, not what sending added to them. It shares the same <see cref="HttpRequestMessage.Content"/>
        /// object, which is sent again rather than buffered. The renewed token comes from the client's default
        /// headers; an <c>Authorization</c> header set on <paramref name="request"/> itself is copied as it was set.
        /// A <c>401</c> answered to the copy is returned.
        /// </para>
        /// <para>
        /// <see cref="ByteArrayContent"/>, <see cref="StringContent"/>, <see cref="FormUrlEncodedContent"/>,
        /// <see cref="ReadOnlyMemoryContent"/> and <c>JsonContent</c> are resent in full, and a
        /// <see cref="StreamContent"/> over a seekable stream is rewound to where it started, so none of them is
        /// resent empty or partial. A <see cref="StreamContent"/> over a stream that cannot seek, such as a network
        /// or pipe stream, cannot be read again, so the retry fails without sending a body: the handler throws an
        /// <see cref="HttpRequestException"/> with no <see cref="HttpRequestException.StatusCode"/> whose
        /// <see cref="Exception.InnerException"/> is the <see cref="InvalidOperationException"/> .NET throws for a
        /// consumed stream. Unlike other failures this client reports that way, sending the same request again
        /// fails the same way; give a body that must survive a <c>401</c> a seekable stream. Any other
        /// <see cref="HttpContent"/> is resent however it serializes a second time.
        /// </para>
        /// </remarks>
        /// <param name="request">The HTTP request message.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The HTTP response message.</returns>
        /// <exception cref="AuthClientException">Thrown as on <see cref="EnsureAuthorizedAsync"/>, which authorizing runs first and which lists everything it can throw.</exception>
        /// <exception cref="HttpRequestException">
        /// Thrown as on <see cref="EnsureAuthorizedAsync"/>, and when the server answers <c>401</c> to a request
        /// whose body is a stream that cannot seek, as the remarks describe.
        /// </exception>
        public async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken = default)
        {
            await EnsureAuthorizedAsync(cancellationToken);

            RequestSnapshot unsentRequest = new RequestSnapshot(request);

            HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken);

            if (response.StatusCode != HttpStatusCode.Unauthorized)
            {
                return response;
            }

            response.Dispose();

            await ForceAuthorizeAsync(cancellationToken);

            // Not disposed after sending, the way HttpClient leaves the request it is given: disposing a request
            // message disposes its content, which is the caller's.
            HttpRequestMessage retryRequest = unsentRequest.CreateCopy();
            return await _httpClient.SendAsync(retryRequest, cancellationToken);
        }

        /// <summary>
        /// Builds a request for one of the convenience send methods with the HTTP version and version policy the
        /// <see cref="HttpClient"/> defaults to, as <see cref="HttpClient.GetAsync(string?)"/> and its siblings do;
        /// a new <see cref="HttpRequestMessage"/> would otherwise always ask for HTTP/1.1.
        /// </summary>
        /// <param name="method">The HTTP method.</param>
        /// <param name="requestUri">The request URI.</param>
        /// <returns>The request.</returns>
        private HttpRequestMessage CreateRequest(HttpMethod method, string requestUri)
        {
            return new HttpRequestMessage(method, requestUri)
            {
                Version = _httpClient.DefaultRequestVersion,
                VersionPolicy = _httpClient.DefaultVersionPolicy,
            };
        }

        /// <summary>
        /// Sends a GET request and ensures authorization before sending.
        /// </summary>
        /// <param name="requestUri">The request URI.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The HTTP response message.</returns>
        /// <remarks>Sent through <see cref="SendAsync"/>, which states what happens on a <c>401</c>.</remarks>
        /// <exception cref="AuthClientException">Thrown as on <see cref="EnsureAuthorizedAsync"/>, which authorizing runs first and which lists everything it can throw.</exception>
        /// <exception cref="HttpRequestException">Thrown as on <see cref="EnsureAuthorizedAsync"/>.</exception>
        public async Task<HttpResponseMessage> GetAsync(string requestUri, CancellationToken cancellationToken = default)
        {
            HttpRequestMessage request = CreateRequest(HttpMethod.Get, requestUri);
            return await SendAsync(request, cancellationToken);
        }

        /// <summary>
        /// Sends a POST request and ensures authorization before sending.
        /// </summary>
        /// <param name="requestUri">The request URI.</param>
        /// <param name="content">The HTTP content.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The HTTP response message.</returns>
        /// <remarks>
        /// Sent through <see cref="SendAsync"/>, which states what happens on a <c>401</c>, including which
        /// <paramref name="content"/> cannot be sent again.
        /// </remarks>
        /// <exception cref="AuthClientException">Thrown as on <see cref="EnsureAuthorizedAsync"/>, which authorizing runs first and which lists everything it can throw.</exception>
        /// <exception cref="HttpRequestException">Thrown as on <see cref="SendAsync"/>.</exception>
        public async Task<HttpResponseMessage> PostAsync(string requestUri, HttpContent content, CancellationToken cancellationToken = default)
        {
            HttpRequestMessage request = CreateRequest(HttpMethod.Post, requestUri);
            request.Content = content;
            return await SendAsync(request, cancellationToken);
        }

        /// <summary>
        /// Disposes of the client. Note that the HttpClient is not disposed as it's managed externally.
        /// </summary>
        public void Dispose()
        {
            if (!_disposed)
            {
                _authLock.Dispose();
                // Don't dispose the HttpClient as it's managed externally
                _disposed = true;
            }
        }

        /// <summary>
        /// The credentials this client re-authenticates with, and the auth request body they produce.
        /// </summary>
        /// <remarks>
        /// An implementation holds every credential its kind needs and no field for a credential it does not
        /// use, so there is no state a mode can leave unset. The <see cref="AuthorizedHttpClient"/> constructors
        /// reject a null or empty credential before building one, so an instance always carries a value worth
        /// sending. A client constructed pre-authorized holds no instance at all.
        /// </remarks>
        private interface IAuthCredentials
        {
            /// <summary>
            /// The authentication mode these credentials represent.
            /// </summary>
            AuthType Type { get; }

            /// <summary>
            /// The endpoint path these credentials are posted to, relative to the client's base address.
            /// </summary>
            string AuthEndpoint { get; }

            /// <summary>
            /// Builds the JSON body of the authentication request for these credentials.
            /// </summary>
            /// <param name="clientId">
            /// The optional client identifier. Deliberately passed to every implementation and used only by
            /// <see cref="ApiKeyCredentials"/>: <see cref="ClientId"/> is settable after construction, so it has
            /// to be read at authentication time rather than captured when the credentials are built.
            /// </param>
            /// <returns>The JSON body to post to the auth endpoint.</returns>
            string CreateAuthRequestJson(string? clientId);
        }

        /// <summary>
        /// An API key, posted as an <see cref="ApiKeyAuthRequest"/>.
        /// </summary>
        private sealed class ApiKeyCredentials : IAuthCredentials
        {
            private readonly string _apiKey;

            public ApiKeyCredentials(string apiKey, string authEndpoint)
            {
                _apiKey = apiKey;
                AuthEndpoint = authEndpoint;
            }

            public AuthType Type => AuthType.ApiKey;

            public string AuthEndpoint { get; }

            public string CreateAuthRequestJson(string? clientId)
            {
                return new ApiKeyAuthRequest(_apiKey, clientId).ToJson();
            }
        }

        /// <summary>
        /// A username and password, posted as a <see cref="LoginAuthRequest"/>.
        /// </summary>
        private sealed class UsernamePasswordCredentials : IAuthCredentials
        {
            private readonly string _username;
            private readonly string _password;

            public UsernamePasswordCredentials(string username, string password, string authEndpoint)
            {
                _username = username;
                _password = password;
                AuthEndpoint = authEndpoint;
            }

            public AuthType Type => AuthType.UsernamePassword;

            public string AuthEndpoint { get; }

            public string CreateAuthRequestJson(string? clientId)
            {
                return new LoginAuthRequest(_username, _password).ToJson();
            }
        }

        /// <summary>
        /// The outcome of one attempt to redeem the refresh token.
        /// </summary>
        /// <remarks>
        /// Built only through <see cref="Renewed"/>, <see cref="Refused"/> and <see cref="ServerFailed"/>, so a
        /// renewal cannot carry a failure, a failure cannot be reported without the answer the server gave, and no
        /// attempt carries both a refusal and a server failure.
        /// </remarks>
        private sealed class RefreshAttempt
        {
            /// <summary>
            /// The token was renewed.
            /// </summary>
            public static readonly RefreshAttempt Renewed = new RefreshAttempt(isRenewed: true, serverFailure: null, refusal: null, refusalReason: null);

            private RefreshAttempt(bool isRenewed, HttpRequestException? serverFailure, HttpRequestException? refusal, string? refusalReason)
            {
                IsRenewed = isRenewed;
                ServerFailure = serverFailure;
                Refusal = refusal;
                RefusalReason = refusalReason;
            }

            /// <summary>
            /// Whether the token was renewed.
            /// </summary>
            public bool IsRenewed { get; }

            /// <summary>
            /// The server's answer when it failed rather than refused and the refresh token was kept, or <c>null</c>
            /// otherwise.
            /// </summary>
            public HttpRequestException? ServerFailure { get; }

            /// <summary>
            /// The server's answer when it refused the refresh token and the token was cleared, or <c>null</c>
            /// otherwise.
            /// </summary>
            public HttpRequestException? Refusal { get; }

            /// <summary>
            /// Why the server refused the refresh token, when its answer said so; <c>null</c> otherwise.
            /// </summary>
            public string? RefusalReason { get; }

            /// <summary>
            /// The server failed rather than refused, and the refresh token was kept.
            /// </summary>
            /// <param name="failure">The server's answer, with its status set.</param>
            /// <returns>An attempt carrying <paramref name="failure"/> as its server failure.</returns>
            public static RefreshAttempt ServerFailed(HttpRequestException failure)
            {
                return new RefreshAttempt(isRenewed: false, serverFailure: failure, refusal: null, refusalReason: null);
            }

            /// <summary>
            /// The server refused the refresh token, which has been cleared.
            /// </summary>
            /// <param name="refusal">The server's answer, with its status set.</param>
            /// <param name="reason">Why it refused, when its answer said so, or <c>null</c>.</param>
            /// <returns>An attempt carrying <paramref name="refusal"/> as its refusal.</returns>
            public static RefreshAttempt Refused(HttpRequestException refusal, string? reason)
            {
                return new RefreshAttempt(isRenewed: false, serverFailure: null, refusal: refusal, refusalReason: reason);
            }
        }
    }
}