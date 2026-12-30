using System.Text.Json.Nodes;
using Microsoft.Kiota.Abstractions.Serialization;

namespace EasyReasy.Commands.Kiota
{
    /// <summary>
    /// Answers a command with generated models, spelled as the API spells them.
    /// </summary>
    public static class ModelExtensions
    {
        /// <summary>
        /// Answers one model as a JSON object.
        /// </summary>
        /// <typeparam name="T">The model.</typeparam>
        /// <param name="model">The model.</param>
        /// <returns>The result.</returns>
        public static CommandResult ToResult<T>(this T model)
            where T : IParsable
        {
            return CommandResult.FromNode(ModelJson.Of(model));
        }

        /// <summary>
        /// Answers models as a JSON array.
        /// </summary>
        /// <typeparam name="T">The model.</typeparam>
        /// <param name="models">The models.</param>
        /// <returns>The result.</returns>
        public static CommandResult ToResult<T>(this IEnumerable<T> models)
            where T : IParsable
        {
            return CommandResult.FromNode(ModelJson.Of(models));
        }

        /// <summary>
        /// Writes a model as a JSON node, for a command that answers it inside an object of its own.
        /// </summary>
        /// <typeparam name="T">The model.</typeparam>
        /// <param name="model">The model; null gives null.</param>
        /// <returns>The node.</returns>
        public static JsonNode? ToJsonNode<T>(this T? model)
            where T : class, IParsable
        {
            return model == null ? null : ModelJson.Of(model);
        }
    }
}
