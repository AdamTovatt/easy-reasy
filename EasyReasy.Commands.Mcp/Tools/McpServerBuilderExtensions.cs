using Microsoft.Extensions.DependencyInjection;

namespace EasyReasy.Commands.Mcp
{
    /// <summary>
    /// Serves a catalog's commands from an MCP server.
    /// </summary>
    public static class McpServerBuilderExtensions
    {
        /// <summary>
        /// Adds every command <paramref name="catalog"/> offers as a tool.
        /// </summary>
        /// <typeparam name="TContext">What the commands are built from.</typeparam>
        /// <param name="builder">The MCP server, from <c>AddMcpServer()</c>.</param>
        /// <param name="catalog">The commands.</param>
        /// <param name="createContext">
        /// Makes what a call's command is built from, acting as whoever made the call. A failure of it is logged, and the caller
        /// told only that the server failed.
        /// </param>
        /// <param name="fileScheme">
        /// The scheme of the address a file is answered under, <c>&lt;scheme&gt;://files/&lt;name&gt;</c>, such as the application's
        /// name. The address only names the file: a client saves it by its last part and does not fetch it.
        /// </param>
        /// <returns><paramref name="builder"/>.</returns>
        /// <exception cref="ArgumentException">If <paramref name="fileScheme"/> is not a valid scheme.</exception>
        public static IMcpServerBuilder WithCommands<TContext>(
            this IMcpServerBuilder builder, CommandCatalog<TContext> catalog, Func<McpToolCall, TContext> createContext, string fileScheme)
        {
            if (!Uri.CheckSchemeName(fileScheme))
            {
                throw new ArgumentException($"'{fileScheme}' is not a URI scheme: a letter, then letters, digits, '+', '-' and '.'.", nameof(fileScheme));
            }

            return builder.WithTools(new ToolHost<TContext>(catalog).Tools.Select(tool => new CommandMcpTool<TContext>(tool, createContext, fileScheme)));
        }
    }
}
