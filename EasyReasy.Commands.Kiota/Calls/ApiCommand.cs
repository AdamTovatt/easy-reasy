using System.Text.Json.Nodes;
using Microsoft.Kiota.Abstractions;
using Microsoft.Kiota.Abstractions.Serialization;

namespace EasyReasy.Commands.Kiota
{
    /// <summary>
    /// Creates commands that make one or a few generated calls, so that such a command needs no class of its own: the
    /// definition's <c>Create</c> reads the arguments and returns one of these.
    /// </summary>
    /// <remarks>
    /// Each command opens one connection when it runs and disposes of it when it ends. A missing answer is an error where the
    /// answer is the command's result (<see cref="ApiAnswer.Required{T}"/>), and ignored where it is not. A failed call ends the
    /// command, and the calls after it are not made.
    /// </remarks>
    public static class ApiCommand
    {
        /// <summary>
        /// One call, answering the model it returns.
        /// </summary>
        /// <typeparam name="TConnection">The application's connection.</typeparam>
        /// <typeparam name="TApi">Where its generated calls start.</typeparam>
        /// <typeparam name="T">The model.</typeparam>
        /// <param name="connector">Opens the connection.</param>
        /// <param name="call">The generated call.</param>
        /// <returns>The command.</returns>
        public static ICommand Model<TConnection, TApi, T>(
            IApiConnector<TConnection, TApi> connector, Func<TApi, CancellationToken, Task<T?>> call)
            where TConnection : IApiConnection<TApi>
            where T : class, IParsable
        {
            return Run(connector, (connection, cancellationToken) => ReadAsync(connection.Api, call, cancellationToken));
        }

        /// <summary>
        /// One call, answering the models it returns as an array.
        /// </summary>
        /// <typeparam name="TConnection">The application's connection.</typeparam>
        /// <typeparam name="TApi">Where its generated calls start.</typeparam>
        /// <typeparam name="T">The model of one entry.</typeparam>
        /// <param name="connector">Opens the connection.</param>
        /// <param name="call">The generated call.</param>
        /// <returns>The command.</returns>
        public static ICommand Models<TConnection, TApi, T>(
            IApiConnector<TConnection, TApi> connector, Func<TApi, CancellationToken, Task<List<T>?>> call)
            where TConnection : IApiConnection<TApi>
            where T : IParsable
        {
            return Run(connector, async (connection, cancellationToken) =>
                ApiAnswer.Required(await call(connection.Api, cancellationToken)).ToResult());
        }

        /// <summary>
        /// One call, answering the plain values it returns, such as numbers or names, as an array.
        /// </summary>
        /// <typeparam name="TConnection">The application's connection.</typeparam>
        /// <typeparam name="TApi">Where its generated calls start.</typeparam>
        /// <typeparam name="T">The values' type.</typeparam>
        /// <param name="connector">Opens the connection.</param>
        /// <param name="call">The generated call.</param>
        /// <returns>The command.</returns>
        public static ICommand Values<TConnection, TApi, T>(
            IApiConnector<TConnection, TApi> connector, Func<TApi, CancellationToken, Task<List<T>?>> call)
            where TConnection : IApiConnection<TApi>
        {
            return Run(connector, async (connection, cancellationToken) =>
                CommandResult.FromValues(ApiAnswer.Required(await call(connection.Api, cancellationToken))));
        }

        /// <summary>
        /// A write, then the read of what it wrote, which is answered.
        /// </summary>
        /// <typeparam name="TConnection">The application's connection.</typeparam>
        /// <typeparam name="TApi">Where its generated calls start.</typeparam>
        /// <typeparam name="T">The model the read returns.</typeparam>
        /// <param name="connector">Opens the connection.</param>
        /// <param name="write">The generated write.</param>
        /// <param name="read">The generated read of the record as it then stands.</param>
        /// <returns>The command.</returns>
        public static ICommand WriteThenRead<TConnection, TApi, T>(
            IApiConnector<TConnection, TApi> connector,
            Func<TApi, CancellationToken, Task> write,
            Func<TApi, CancellationToken, Task<T?>> read)
            where TConnection : IApiConnection<TApi>
            where T : class, IParsable
        {
            return Run(connector, async (connection, cancellationToken) =>
            {
                await ApiAnswer.DiscardAsync(write(connection.Api, cancellationToken));
                return await ReadAsync(connection.Api, read, cancellationToken);
            });
        }

        /// <summary>
        /// A write, answering <paramref name="report"/> once it has succeeded, for a write that leaves no record to read.
        /// </summary>
        /// <typeparam name="TConnection">The application's connection.</typeparam>
        /// <typeparam name="TApi">Where its generated calls start.</typeparam>
        /// <param name="connector">Opens the connection.</param>
        /// <param name="write">The generated write.</param>
        /// <param name="report">The command's result, such as which record was deleted.</param>
        /// <returns>The command.</returns>
        public static ICommand WriteThenReport<TConnection, TApi>(
            IApiConnector<TConnection, TApi> connector, Func<TApi, CancellationToken, Task> write, JsonObject report)
            where TConnection : IApiConnection<TApi>
        {
            return Run(connector, async (connection, cancellationToken) =>
            {
                await ApiAnswer.DiscardAsync(write(connection.Api, cancellationToken));
                return CommandResult.FromNode(report);
            });
        }

        /// <summary>
        /// An update of a record the API can only replace whole: reads the record, writes it back changed, and reads it again for
        /// the result.
        /// </summary>
        /// <remarks>
        /// A change someone else makes between the read and the write is overwritten. Where the API supports a conditional write,
        /// such as with an ETag or a version field, make <paramref name="write"/> one.
        /// </remarks>
        /// <typeparam name="TConnection">The application's connection.</typeparam>
        /// <typeparam name="TApi">Where its generated calls start.</typeparam>
        /// <typeparam name="T">The model the read returns.</typeparam>
        /// <param name="connector">Opens the connection.</param>
        /// <param name="read">The generated read of the record.</param>
        /// <param name="write">The generated write, given the record as it was read.</param>
        /// <returns>The command.</returns>
        public static ICommand ReadThenUpdate<TConnection, TApi, T>(
            IApiConnector<TConnection, TApi> connector,
            Func<TApi, CancellationToken, Task<T?>> read,
            Func<TApi, T, CancellationToken, Task> write)
            where TConnection : IApiConnection<TApi>
            where T : class, IParsable
        {
            return Run(connector, async (connection, cancellationToken) =>
            {
                T stored = ApiAnswer.Required(await read(connection.Api, cancellationToken));
                await ApiAnswer.DiscardAsync(write(connection.Api, stored, cancellationToken));
                return await ReadAsync(connection.Api, read, cancellationToken);
            });
        }

        /// <summary>
        /// A write whose body is sent as written, answering the model it returns.
        /// </summary>
        /// <typeparam name="TConnection">The application's connection.</typeparam>
        /// <typeparam name="TApi">Where its generated calls start.</typeparam>
        /// <typeparam name="TBody">The body's model.</typeparam>
        /// <typeparam name="T">The answer's model.</typeparam>
        /// <param name="connector">Opens the connection.</param>
        /// <param name="body">The body.</param>
        /// <param name="request">The generated <c>To…RequestInformation</c>, given the body's model.</param>
        /// <param name="factory">The answer model's <c>CreateFromDiscriminatorValue</c>.</param>
        /// <returns>The command.</returns>
        public static ICommand SendForModel<TConnection, TApi, TBody, T>(
            IApiConnector<TConnection, TApi> connector, JsonBody<TBody> body, Func<TApi, TBody, RequestInformation> request, ParsableFactory<T> factory)
            where TConnection : IApiConnection<TApi>
            where TBody : IParsable
            where T : class, IParsable
        {
            return Run(connector, async (connection, cancellationToken) =>
            {
                T? answer = await connection.Adapter.SendJsonAsync(request(connection.Api, body.Model), body, factory, cancellationToken);
                return ApiAnswer.Required(answer).ToResult();
            });
        }

        /// <summary>
        /// A write whose body is sent as written, answering the models it returns as an array.
        /// </summary>
        /// <typeparam name="TConnection">The application's connection.</typeparam>
        /// <typeparam name="TApi">Where its generated calls start.</typeparam>
        /// <typeparam name="TBody">The body's model.</typeparam>
        /// <typeparam name="T">The model of one entry of the answer.</typeparam>
        /// <param name="connector">Opens the connection.</param>
        /// <param name="body">The body.</param>
        /// <param name="request">The generated <c>To…RequestInformation</c>, given the body's model.</param>
        /// <param name="factory">The entry model's <c>CreateFromDiscriminatorValue</c>.</param>
        /// <returns>The command.</returns>
        public static ICommand SendForModels<TConnection, TApi, TBody, T>(
            IApiConnector<TConnection, TApi> connector, JsonBody<TBody> body, Func<TApi, TBody, RequestInformation> request, ParsableFactory<T> factory)
            where TConnection : IApiConnection<TApi>
            where TBody : IParsable
            where T : IParsable
        {
            return Run(connector, async (connection, cancellationToken) =>
            {
                List<T>? answer = await connection.Adapter.SendJsonForListAsync(request(connection.Api, body.Model), body, factory, cancellationToken);
                return ApiAnswer.Required(answer).ToResult();
            });
        }

        /// <summary>
        /// A write whose body is sent as written, then the read of what it wrote, which is answered.
        /// </summary>
        /// <typeparam name="TConnection">The application's connection.</typeparam>
        /// <typeparam name="TApi">Where its generated calls start.</typeparam>
        /// <typeparam name="TBody">The body's model.</typeparam>
        /// <typeparam name="T">The model the read returns.</typeparam>
        /// <param name="connector">Opens the connection.</param>
        /// <param name="body">The body.</param>
        /// <param name="request">The generated <c>To…RequestInformation</c>, given the body's model.</param>
        /// <param name="read">The generated read of the record as it then stands.</param>
        /// <returns>The command.</returns>
        public static ICommand SendThenRead<TConnection, TApi, TBody, T>(
            IApiConnector<TConnection, TApi> connector,
            JsonBody<TBody> body,
            Func<TApi, TBody, RequestInformation> request,
            Func<TApi, CancellationToken, Task<T?>> read)
            where TConnection : IApiConnection<TApi>
            where TBody : IParsable
            where T : class, IParsable
        {
            return Run(connector, async (connection, cancellationToken) =>
            {
                await connection.Adapter.SendJsonAsync(request(connection.Api, body.Model), body, cancellationToken);
                return await ReadAsync(connection.Api, read, cancellationToken);
            });
        }

        /// <summary>
        /// A command that fits none of the other methods, written as a function of the connection.
        /// </summary>
        /// <typeparam name="TConnection">The application's connection.</typeparam>
        /// <typeparam name="TApi">Where its generated calls start.</typeparam>
        /// <param name="connector">Opens the connection.</param>
        /// <param name="run">Runs the command and returns its result. The connection is disposed of when it completes.</param>
        /// <returns>The command.</returns>
        public static ICommand Run<TConnection, TApi>(
            IApiConnector<TConnection, TApi> connector, Func<TConnection, CancellationToken, Task<CommandResult>> run)
            where TConnection : IApiConnection<TApi>
        {
            return new ConnectedCommand<TConnection, TApi>(connector, run);
        }

        private static async Task<CommandResult> ReadAsync<TApi, T>(
            TApi api, Func<TApi, CancellationToken, Task<T?>> read, CancellationToken cancellationToken)
            where T : class, IParsable
        {
            return ApiAnswer.Required(await read(api, cancellationToken)).ToResult();
        }
    }
}
