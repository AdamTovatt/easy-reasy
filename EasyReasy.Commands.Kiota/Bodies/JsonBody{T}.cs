using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Kiota.Abstractions.Serialization;

namespace EasyReasy.Commands.Kiota
{
    /// <summary>
    /// A request body as JSON, sent as written, with the generated model it was checked against. Made by
    /// <see cref="RequestBodyExtensions.ReadAs{T}"/> from what a caller gave, or by <see cref="EveryField"/> from a model the
    /// command built.
    /// </summary>
    /// <remarks>
    /// Sent as written rather than as the model serializes, because a generated model leaves out every field that is null: a
    /// caller could then neither set a field to null nor send one the API requires to be there even when it is null.
    /// </remarks>
    /// <typeparam name="T">The generated request model.</typeparam>
    public sealed class JsonBody<T>
        where T : IParsable
    {
        internal JsonBody(T model, string json)
        {
            Model = model;
            Json = json;
        }

        /// <summary>
        /// The body as the model read it, to build the request with and to look into. A change to it is not sent.
        /// </summary>
        public T Model { get; }

        /// <summary>
        /// The body as it is sent.
        /// </summary>
        public string Json { get; }

        /// <summary>
        /// The body <paramref name="model"/> makes, with each of its own fields that holds no value written as null rather than
        /// left out. A nested model's fields are written as it writes them.
        /// </summary>
        /// <param name="model">The body, built by the command.</param>
        /// <returns>The body.</returns>
        public static JsonBody<T> EveryField(T model)
        {
            JsonObject written = ModelJson.Of(model)?.AsObject()
                ?? throw new InvalidOperationException($"{typeof(T).Name} serialized as nothing.");

            foreach (string field in model.GetFieldDeserializers().Keys.Where(field => !written.ContainsKey(field)))
            {
                written[field] = null;
            }

            return new JsonBody<T>(model, written.ToJsonString());
        }
    }
}
