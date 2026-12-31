namespace EasyReasy.Auth
{
    /// <summary>
    /// The application's record of the browser-redirect sign-in flows that have completed, so each completes once. A
    /// flow whose state travels sealed in the browser (OpenID Connect) carries no record of its own use, so the sign-in
    /// package claims the flow's id here as the last step of a completion, and refuses the completion when the id was
    /// claimed before.
    /// </summary>
    /// <remarks>
    /// Keep the ids where every application instance reads them and a restart keeps them, such as a database table with
    /// the id as its primary key: a store in one process's memory lets a flow complete again on another instance or after
    /// a restart. <see cref="TryClaimAsync"/> must be atomic, and its write committed when its task completes. One store
    /// serves every sign-in package, since flow ids are random.
    /// </remarks>
    public interface ICompletedFlowStore
    {
        /// <summary>
        /// Atomically records a flow as completed, unless it already is (in SQL, an <c>INSERT ... ON CONFLICT (flow_id) DO
        /// NOTHING</c> and a check that one row was affected). Of any number of calls for one id, at the same time or
        /// one after another, exactly one returns true. Reading first and writing after is not atomic.
        /// </summary>
        /// <param name="flowId">The flow's id (<see cref="FlowBinding.FlowId"/>): 22 characters, case-sensitive.</param>
        /// <param name="expiresAt">The UTC time the flow's state expires. The id must be kept until then; after it the
        /// state is refused as expired.</param>
        /// <param name="cancellationToken">A token to cancel the operation.</param>
        /// <returns><c>true</c> for the first call for the id, <c>false</c> for every later one.</returns>
        Task<bool> TryClaimAsync(string flowId, DateTime expiresAt, CancellationToken cancellationToken = default);

        /// <summary>
        /// Deletes every id whose expiry is at or before <paramref name="now"/>, and no other. The sign-in package's sweep
        /// calls it; every application instance runs its own sweep, so calls can overlap and each must be safe beside
        /// another.
        /// </summary>
        /// <param name="now">The UTC time the expiries are compared with. The sweep passes a time somewhat behind its clock,
        /// so compare with this and not with the store's own clock.</param>
        /// <param name="cancellationToken">A token to cancel the operation.</param>
        Task DeleteExpiredAsync(DateTime now, CancellationToken cancellationToken = default);
    }
}
