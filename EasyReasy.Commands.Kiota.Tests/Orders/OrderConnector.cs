namespace EasyReasy.Commands.Kiota.Tests
{
    /// <summary>
    /// Opens connections to <see cref="OrderApi"/>, noting that and everything done over them.
    /// </summary>
    internal sealed class OrderConnector : IOrderConnector
    {
        private readonly ScriptedApi _server;

        /// <param name="server">Answers the bodies sent as written.</param>
        public OrderConnector(ScriptedApi server)
        {
            _server = server;
        }

        public List<string> Steps { get; } = new List<string>();

        public CancellationToken Token { get; private set; }

        /// <summary>
        /// Run as a call is made, given how many have been made with it.
        /// </summary>
        public Action<OrderApi, int>? OnCall { get; init; }

        public Task<OrderConnection> ConnectAsync(CancellationToken cancellationToken)
        {
            Token = cancellationToken;
            Steps.Add("connect");
            return Task.FromResult(new OrderConnection(new OrderApi(Steps, OnCall), _server.Adapter, Steps));
        }
    }
}
