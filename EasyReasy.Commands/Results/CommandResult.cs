using System.Text.Json;
using System.Text.Json.Nodes;

namespace EasyReasy.Commands
{
    /// <summary>
    /// What a command that succeeded answers: a JSON document, and for a tool perhaps a file beside it.
    /// </summary>
    /// <param name="Json">The JSON document.</param>
    public sealed record CommandResult(string Json)
    {
        /// <summary>
        /// The file answered beside <see cref="Json"/>, if any. Only a command offered as a tool alone sets it.
        /// </summary>
        public CommandFile? File { get; init; }

        /// <summary>
        /// Answers a JSON node the command built, text in any language written as itself.
        /// </summary>
        /// <param name="node">The node; null answers <c>null</c>.</param>
        /// <returns>The result.</returns>
        public static CommandResult FromNode(JsonNode? node)
        {
            return new CommandResult(node?.ToJsonString(CommandJson.WriterOptions) ?? "null");
        }

        /// <summary>
        /// Answers plain values, such as numbers or names, as a JSON array.
        /// </summary>
        /// <typeparam name="T">The values' type.</typeparam>
        /// <param name="values">The values.</param>
        /// <returns>The result.</returns>
        public static CommandResult FromValues<T>(IEnumerable<T> values)
        {
            return FromNode(JsonSerializer.SerializeToNode(values.ToList()));
        }
    }
}
