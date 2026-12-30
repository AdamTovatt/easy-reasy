using System.Security.Claims;

namespace EasyReasy.Commands.Mcp
{
    /// <summary>
    /// One call of a tool, as the application makes its commands' context from it.
    /// </summary>
    public sealed class McpToolCall
    {
        internal McpToolCall(IServiceProvider services, ClaimsPrincipal? user)
        {
            Services = services;
            User = user;
        }

        /// <summary>
        /// The services of the request the call came in.
        /// </summary>
        public IServiceProvider Services { get; }

        /// <summary>
        /// Who made the call, as the endpoint's authentication established; null when nothing did.
        /// </summary>
        public ClaimsPrincipal? User { get; }
    }
}
