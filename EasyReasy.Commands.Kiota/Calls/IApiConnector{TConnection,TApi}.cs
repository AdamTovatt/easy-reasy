namespace EasyReasy.Commands.Kiota
{
    /// <summary>
    /// Opens a connection to the API as whoever a command acts for. The application's own: which server, which credential and
    /// how a refusal is worded are decided here and seen by nothing else.
    /// </summary>
    /// <typeparam name="TConnection">The application's connection.</typeparam>
    /// <typeparam name="TApi">Where its generated calls start.</typeparam>
    public interface IApiConnector<TConnection, TApi>
        where TConnection : IApiConnection<TApi>
    {
        /// <summary>
        /// Opens a connection for one command.
        /// </summary>
        /// <param name="cancellationToken">Cancels the opening.</param>
        /// <returns>The connection. The caller disposes of it.</returns>
        Task<TConnection> ConnectAsync(CancellationToken cancellationToken);
    }
}
