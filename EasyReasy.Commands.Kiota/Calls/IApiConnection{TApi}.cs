using Microsoft.Kiota.Abstractions;

namespace EasyReasy.Commands.Kiota
{
    /// <summary>
    /// An authenticated line to the API for the length of one command. The application makes it, and may give it more for its own
    /// commands to use.
    /// </summary>
    /// <typeparam name="TApi">The generated client, or the part of it every call starts from.</typeparam>
    public interface IApiConnection<TApi> : IDisposable
    {
        /// <summary>
        /// Where every generated call starts.
        /// </summary>
        TApi Api { get; }

        /// <summary>
        /// The adapter <see cref="Api"/> sends on, for a body sent as written.
        /// </summary>
        IRequestAdapter Adapter { get; }
    }
}
