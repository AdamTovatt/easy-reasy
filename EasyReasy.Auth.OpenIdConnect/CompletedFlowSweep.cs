using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace EasyReasy.Auth.OpenIdConnect
{
    /// <summary>
    /// Deletes the completed flows whose state has expired, every hour, through
    /// <see cref="ICompletedFlowStore.DeleteExpiredAsync"/>. Registered once, however many packages on the flow are.
    /// </summary>
    internal sealed class CompletedFlowSweep : StoreSweep
    {
        /// <summary>
        /// Not an option: an expired state is refused with or without its row, so the interval only bounds how long a
        /// small row stays stored, and the packages sharing the sweep have no options in common to set it in.
        /// </summary>
        private static readonly TimeSpan SweepInterval = TimeSpan.FromHours(1);

        /// <summary>
        /// Initializes the sweep.
        /// </summary>
        /// <param name="scopeFactory">Creates the scope each sweep resolves the store in.</param>
        /// <param name="timeProvider">The clock the rows are compared with and the interval is timed by.</param>
        /// <param name="logger">Where a failed sweep is logged.</param>
        public CompletedFlowSweep(IServiceScopeFactory scopeFactory, TimeProvider timeProvider, ILogger<CompletedFlowSweep> logger)
            : base(scopeFactory, SweepInterval, timeProvider, logger)
        {
        }

        /// <inheritdoc />
        protected override Task SweepAsync(IServiceProvider services, DateTime now, CancellationToken cancellationToken)
        {
            // Kept past the expiry for the difference between application instances' clocks: one whose clock runs ahead
            // must not drop a record while another still accepts the state.
            return services.GetRequiredService<ICompletedFlowStore>().DeleteExpiredAsync(now - ExternalSignInClockSkew.Allowance, cancellationToken);
        }
    }
}
