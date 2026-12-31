namespace EasyReasy.Auth.OpenIdConnect.Tests
{
    /// <summary>
    /// A completed flow store that runs a test's own step before each claim reaches the store it wraps: a wait, a move of
    /// the clock, or a failure, as a database call has in it.
    /// </summary>
    internal sealed class InterceptedCompletedFlowStore : ICompletedFlowStore
    {
        private readonly ICompletedFlowStore _inner;
        private readonly Func<CancellationToken, Task> _beforeClaim;

        public InterceptedCompletedFlowStore(ICompletedFlowStore inner, Func<CancellationToken, Task> beforeClaim)
        {
            _inner = inner;
            _beforeClaim = beforeClaim;
        }

        public async Task<bool> TryClaimAsync(string flowId, DateTime expiresAt, CancellationToken cancellationToken = default)
        {
            await _beforeClaim(cancellationToken);
            return await _inner.TryClaimAsync(flowId, expiresAt, cancellationToken);
        }

        public Task DeleteExpiredAsync(DateTime now, CancellationToken cancellationToken = default)
        {
            return _inner.DeleteExpiredAsync(now, cancellationToken);
        }
    }
}
