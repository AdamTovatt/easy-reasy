using Microsoft.Kiota.Abstractions.Serialization;

namespace EasyReasy.Commands.Kiota
{
    /// <summary>
    /// Reads a command's request body as a generated model.
    /// </summary>
    public static class RequestBodyExtensions
    {
        /// <summary>
        /// Reads <paramref name="body"/> as a <typeparamref name="T"/> and refuses one the model does not carry whole. Call it
        /// where the command is built, so that a body that does not fit is refused before anything is sent.
        /// </summary>
        /// <remarks>
        /// A generated model reads a misspelt field, a value of the wrong type or an enum value it does not know as nothing at
        /// all, without complaint. Every field in the body is therefore checked against what the model read, and one that was
        /// lost is refused by its path, such as <c>lines[1].unitprice</c>. A field left out is the API's to refuse.
        /// </remarks>
        /// <typeparam name="T">The generated request model.</typeparam>
        /// <param name="body">The body the command was given.</param>
        /// <param name="factory">The model's <c>CreateFromDiscriminatorValue</c>.</param>
        /// <returns>The body, to be sent as it was written.</returns>
        /// <exception cref="CommandException">If the body is not JSON, or does not fit the model.</exception>
        public static JsonBody<T> ReadAs<T>(this RequestBody body, ParsableFactory<T> factory)
            where T : class, IParsable
        {
            return new JsonBody<T>(new RequestBodyCheck(body.Origin).Read(body.Json, factory), body.Json);
        }
    }
}
