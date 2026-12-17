namespace EasyReasy.Auth
{
    /// <summary>
    /// Why an <see cref="IRefreshClaimsResolver"/> refused a refresh, as it chose to say with
    /// <see cref="RefreshClaimsDecision.Deny(string)"/>, so the client can tell the user (for example that the session
    /// went idle or the account is locked). Carried on <see cref="RefreshResult.Refusal"/> and
    /// <see cref="BrowserSessionRefreshResult.Refusal"/>, and answered on the wire by
    /// <see cref="RefreshResult.ToRefusalHttpResult"/>.
    /// </summary>
    public sealed class RefreshRefusal
    {
        /// <summary>
        /// Creates a refusal with the code the client is told.
        /// </summary>
        /// <param name="reason">A stable code your application chooses, such as <c>session_idle</c>, sent to the
        /// client as it is: never a message meant for a person, and nothing the caller should not learn.</param>
        /// <exception cref="ArgumentNullException"><paramref name="reason"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="reason"/> is empty or only white space.</exception>
        public RefreshRefusal(string reason)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(reason);
            Reason = reason;
        }

        /// <summary>
        /// The code the client is told, as the resolver gave it.
        /// </summary>
        public string Reason { get; }
    }
}
