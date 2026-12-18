namespace EasyReasy.Auth.Client
{
    /// <summary>
    /// Thrown when a client constructed from an <see cref="AuthResponse"/> needs a new token and has no way to get
    /// one: it holds no credentials, and it either has no refresh token left or the server refused the one it had.
    /// It needs a new token once its token has expired, and also after <see cref="AuthorizedHttpClient.LogoutAsync"/>,
    /// <see cref="AuthorizedHttpClient.ForceReauthorizeAsync"/>, or a <see cref="AuthorizedHttpClient.ForceAuthorizeAsync"/>
    /// with no refresh token.
    /// </summary>
    /// <remarks>
    /// The type is the whole answer: the saved session is spent, and a new client has to be constructed from
    /// credentials. When the server refused the refresh token, <see cref="Exception.InnerException"/> is its
    /// answer, as an <see cref="HttpRequestException"/> with the status set; a <c>404</c> there points at a
    /// misconfigured refresh endpoint rather than a spent session. It is not thrown when the refresh endpoint
    /// failed rather than refused — a status that is not a refusal as <see cref="SignInRefusedException"/>
    /// defines one, or no answer. That surfaces as an <see cref="HttpRequestException"/>, and the refresh token is
    /// kept for the next attempt.
    /// </remarks>
    public class SessionNotRenewableException : AuthClientException
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="SessionNotRenewableException"/> class.
        /// </summary>
        public SessionNotRenewableException()
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="SessionNotRenewableException"/> class with a message.
        /// </summary>
        /// <param name="message">A description of why the session cannot be renewed.</param>
        public SessionNotRenewableException(string message)
            : base(message)
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="SessionNotRenewableException"/> class with a message and
        /// the failure that caused it.
        /// </summary>
        /// <param name="message">A description of why the session cannot be renewed.</param>
        /// <param name="innerException">The failure that caused this one, or <c>null</c> when there was none.</param>
        public SessionNotRenewableException(string message, Exception? innerException)
            : base(message, innerException)
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="SessionNotRenewableException"/> class with a message, why the
        /// server refused the refresh token, and the failure that caused it.
        /// </summary>
        /// <param name="message">A description of why the session cannot be renewed.</param>
        /// <param name="reason">The code the server gave for refusing the refresh token, or <c>null</c> when it gave none.</param>
        /// <param name="innerException">The failure that caused this one, or <c>null</c> when there was none.</param>
        public SessionNotRenewableException(string message, string? reason, Exception? innerException)
            : base(message, innerException)
        {
            Reason = reason;
        }

        /// <summary>
        /// The code the server gave for refusing the refresh token, such as <c>session_idle</c>, or <c>null</c> when it
        /// gave none. An EasyReasy.Auth server gives one when its refresh claims resolver denied the refresh with a
        /// reason, as the <c>reason</c> member of a <c>401</c> <c>application/problem+json</c> body; every other
        /// refusal, and a client that had no refresh token, leaves it <c>null</c>.
        /// </summary>
        public string? Reason { get; }
    }
}
