namespace EasyReasy.Commands.Kiota
{
    /// <summary>
    /// A command that runs over one connection, opened when it starts and disposed of when it ends.
    /// </summary>
    internal sealed class ConnectedCommand<TConnection, TApi> : ICommand
        where TConnection : IApiConnection<TApi>
    {
        private readonly IApiConnector<TConnection, TApi> _connector;
        private readonly Func<TConnection, CancellationToken, Task<CommandResult>> _run;

        public ConnectedCommand(IApiConnector<TConnection, TApi> connector, Func<TConnection, CancellationToken, Task<CommandResult>> run)
        {
            _connector = connector;
            _run = run;
        }

        public async Task<CommandResult> ExecuteAsync(CancellationToken cancellationToken)
        {
            using TConnection connection = await _connector.ConnectAsync(cancellationToken);
            return await _run(connection, cancellationToken);
        }
    }
}
