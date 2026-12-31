namespace EasyReasy.Auth.Testing
{
    /// <summary>
    /// An <see cref="ICompletedFlowStore"/> held in memory, for tests: an app's test host registers it as a singleton in
    /// place of its database store. Thread-safe and atomic, as the interface requires. For test projects only: another
    /// instance or a restarted process has no record of a completed flow, and would complete it again.
    /// </summary>
    public sealed class InMemoryCompletedFlowStore : ICompletedFlowStore
    {
        private readonly object _lock = new object();
        private readonly Dictionary<string, DateTime> _expiryByFlowId = new Dictionary<string, DateTime>(StringComparer.Ordinal);

        /// <summary>
        /// Every completed flow's id with its expiry, copied, for a test's assertions.
        /// </summary>
        public IReadOnlyDictionary<string, DateTime> CompletedFlows
        {
            get
            {
                lock (_lock)
                {
                    return new Dictionary<string, DateTime>(_expiryByFlowId, StringComparer.Ordinal);
                }
            }
        }

        /// <inheritdoc />
        public Task<bool> TryClaimAsync(string flowId, DateTime expiresAt, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(flowId);

            lock (_lock)
            {
                return Task.FromResult(_expiryByFlowId.TryAdd(flowId, expiresAt));
            }
        }

        /// <inheritdoc />
        public Task DeleteExpiredAsync(DateTime now, CancellationToken cancellationToken = default)
        {
            lock (_lock)
            {
                foreach (string flowId in _expiryByFlowId.Where(flow => flow.Value <= now).Select(flow => flow.Key).ToList())
                {
                    _expiryByFlowId.Remove(flowId);
                }
            }

            return Task.CompletedTask;
        }
    }
}
