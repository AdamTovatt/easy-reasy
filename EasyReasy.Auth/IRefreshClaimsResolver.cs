namespace EasyReasy.Auth
{
    /// <summary>
    /// Optional consumer-supplied hook invoked by <see cref="RefreshTokenService"/> on every
    /// refresh, after the stored token has been validated but before anything is written.
    /// </summary>
    /// <remarks>
    /// When registered in DI, the resolver's decision either allows the refresh to proceed —
    /// with the resolver's claims and roles in place of the stored ones on both the new access
    /// token and the newly persisted refresh token — or denies it. Because the resolver runs
    /// before the first write, a denial or a throw leaves the token family exactly as it was,
    /// and the client can retry with the same refresh token.
    ///
    /// When no resolver is registered, refresh behaviour is identical to having no hook at
    /// all: the stored claims and roles are replayed verbatim onto the new tokens.
    ///
    /// Implementations should be resilient to a <see cref="RefreshClaimsContext.HttpContext"/>
    /// of <c>null</c>, which occurs when <see cref="IRefreshTokenService.RefreshAsync"/> is
    /// invoked from a non-HTTP caller such as a background job.
    ///
    /// Implementations should be fast. A client that gives up on a slow refresh and retries
    /// leaves the first request running, and if the retry's new token is used before that
    /// request finishes, the library cannot tell it from a competing holder: it reports
    /// <see cref="RefreshFailureReason.TheftDetected"/> and invalidates the family. Cache hot
    /// lookups; avoid expensive work on the refresh path.
    ///
    /// Resolvers should also avoid side effects on the hot path. The decision returned by the
    /// resolver is not the final outcome of the refresh, which can still fail with
    /// <see cref="RefreshFailureReason.TheftDetected"/> or
    /// <see cref="RefreshFailureReason.TokenInvalidated"/>, and a client whose reply was lost
    /// refreshes with the same token again. Anything the resolver already wrote (audit rows,
    /// counter increments, outbound webhooks) is not rolled back, so any side effect it must
    /// perform should be idempotent.
    /// </remarks>
    public interface IRefreshClaimsResolver
    {
        /// <summary>
        /// Re-evaluates claims and roles for a refresh request, or denies the refresh.
        /// </summary>
        /// <param name="context">What is known about the refresh token that just validated and its request.</param>
        /// <param name="cancellationToken">A token to cancel the operation.</param>
        /// <returns>
        /// A <see cref="RefreshClaimsDecision"/> describing the resolver's verdict. Exceptions
        /// thrown from this method propagate out of <see cref="IRefreshTokenService.RefreshAsync"/>
        /// with nothing written to the store, so the client can retry once the
        /// underlying issue is resolved. Before the exception propagates, a synthetic
        /// <see cref="RefreshFailureReason.ResolverError"/> result is emitted to
        /// <see cref="IAuthAuditLogger.OnRefreshAsync"/> so the audit trail remains the
        /// authoritative record of every refresh outcome (ISO 27001 A.12.4.1). Consumers
        /// that prefer graceful failure without surfacing an exception should catch internally
        /// and return <see cref="RefreshClaimsDecision.Deny()"/> instead.
        /// </returns>
        Task<RefreshClaimsDecision> ResolveAsync(RefreshClaimsContext context, CancellationToken cancellationToken);
    }
}
