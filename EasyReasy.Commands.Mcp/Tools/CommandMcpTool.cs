using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace EasyReasy.Commands.Mcp
{
    /// <summary>
    /// One command as an MCP tool.
    /// </summary>
    internal sealed class CommandMcpTool<TContext> : McpServerTool
    {
        private readonly CommandTool<TContext> _tool;
        private readonly Func<McpToolCall, TContext> _createContext;
        private readonly string _fileScheme;

        public CommandMcpTool(CommandTool<TContext> tool, Func<McpToolCall, TContext> createContext, string fileScheme)
        {
            _tool = tool;
            _createContext = createContext;
            _fileScheme = fileScheme;
            ProtocolTool = new Tool
            {
                Name = tool.Name,
                Description = tool.Description,
                InputSchema = tool.InputSchema,
                Annotations = new ToolAnnotations
                {
                    ReadOnlyHint = tool.Effect == CommandEffect.ReadOnly,
                    // Said even when it is false: a client takes a tool that says nothing for a destructive one.
                    DestructiveHint = tool.Effect == CommandEffect.Destructive,
                },
            };
        }

        public override Tool ProtocolTool { get; }

        public override IReadOnlyList<object> Metadata => Array.Empty<object>();

        public override async ValueTask<CallToolResult> InvokeAsync(
            RequestContext<CallToolRequestParams> request, CancellationToken cancellationToken = default)
        {
            IServiceProvider services = request.Services
                ?? throw new InvalidOperationException("A tool call arrived without its request's services.");

            ToolCallOutcome outcome = await _tool.RunAsync(
                request.Params?.Arguments, () => _createContext(new McpToolCall(services, request.User)), cancellationToken);

            if (outcome.HostFailure != null)
            {
                services.GetRequiredService<ILoggerFactory>().CreateLogger(ToolLog.Category).LogError(
                    outcome.HostFailure, "The {Tool} tool failed for a reason its caller cannot fix: {Line}", _tool.Name, ErrorLine.For(outcome.HostFailure));
            }

            List<ContentBlock> content = new List<ContentBlock> { new TextContentBlock { Text = outcome.Text } };

            if (outcome.File != null)
            {
                content.Add(FileContent.For(outcome.File, _fileScheme));
            }

            return new CallToolResult { Content = content, IsError = outcome.IsError };
        }
    }
}
