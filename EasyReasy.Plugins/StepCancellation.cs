namespace EasyReasy.Plugins
{
    /// <summary>
    /// The cancellation a plugin's code is given for one step, following the server's own tokens until the step has ended. What
    /// plugins do as a token is cancelled runs in whoever cancels it: with the server's token that is the server, which one that
    /// blocks would hold and one that throws would fail. Here it is a thread of its own.
    /// </summary>
    internal sealed class StepCancellation : IDisposable
    {
        // Not disposed, as the plugin may still be busy with its cancellation. It holds nothing that must be.
        private readonly CancellationTokenSource _source = new CancellationTokenSource();
        private readonly List<CancellationTokenRegistration> _followed;
        private readonly Action<Exception> _onFailure;

        /// <param name="onFailure">Given what the plugin's code throws as the step is cancelled.</param>
        /// <param name="followed">The server's tokens.</param>
        public StepCancellation(Action<Exception> onFailure, params CancellationToken[] followed)
        {
            _onFailure = onFailure;
            if (followed.Any(token => token.IsCancellationRequested))
            {
                // Nobody has the token yet.
                _source.Cancel();
            }

            _followed = followed.Select(token => token.Register(() => _ = Task.Run(Cancel, CancellationToken.None))).ToList();
        }

        public CancellationToken Token => _source.Token;

        public void Dispose()
        {
            _followed.ForEach(registration => registration.Dispose());
        }

        private void Cancel()
        {
            try
            {
                _source.Cancel();
            }
            catch (Exception exception)
            {
                _onFailure(exception);
            }
        }
    }
}
