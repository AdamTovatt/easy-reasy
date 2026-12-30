using System.Collections;
using System.Text.Json;
using Microsoft.Kiota.Abstractions.Serialization;
using Microsoft.Kiota.Serialization.Json;

namespace EasyReasy.Commands.Kiota
{
    /// <summary>
    /// Walks a request body beside the generated model read from it, and refuses what the model did not read
    /// (see <see cref="RequestBodyExtensions.ReadAs{T}"/>).
    /// </summary>
    internal sealed class RequestBodyCheck
    {
        private readonly RequestBodyOrigin _origin;

        public RequestBodyCheck(RequestBodyOrigin origin)
        {
            _origin = origin;
        }

        public T Read<T>(string json, ParsableFactory<T> factory)
            where T : class, IParsable
        {
            using JsonDocument document = Parse(json);

            T model;
            try
            {
                model = new JsonParseNode(document.RootElement).GetObjectValue(factory)
                    ?? throw new CommandException($"{_origin.Subject} holds no {typeof(T).Name}; it should hold a JSON object.");
            }
            catch (Exception exception) when (exception is FormatException or InvalidOperationException or JsonException or OverflowException)
            {
                // A value the reader converts rather than looks up, such as a number too large for its field, throws instead of
                // reading as null.
                throw new CommandException($"{_origin.Subject} does not fit {typeof(T).Name}: {exception.Message}", exception);
            }

            CheckObject(document.RootElement, model, path: string.Empty);
            return model;
        }

        private JsonDocument Parse(string json)
        {
            try
            {
                return JsonDocument.Parse(json);
            }
            catch (JsonException exception)
            {
                throw new CommandException($"{_origin.Subject} is not valid JSON: {exception.Message}", exception);
            }
        }

        private void CheckObject(JsonElement given, IParsable model, string path)
        {
            if (given.ValueKind != JsonValueKind.Object)
            {
                throw Refused(path, $"should be an object ({model.GetType().Name})");
            }

            IDictionary<string, Action<IParseNode>> fields = model.GetFieldDeserializers();

            if (fields.Count == 0 && model is IAdditionalDataHolder)
            {
                // A free-form object: the API names no fields, so none can be misspelt.
                return;
            }

            foreach (JsonProperty property in given.EnumerateObject())
            {
                string fieldPath = path.Length == 0 ? property.Name : $"{path}.{property.Name}";

                if (!fields.TryGetValue(property.Name, out Action<IParseNode>? field))
                {
                    throw Refused(fieldPath, $"is not a field of {model.GetType().Name}; its fields are {string.Join(", ", fields.Keys)}");
                }

                if (property.Value.ValueKind == JsonValueKind.Null)
                {
                    continue;
                }

                // Read once more through a node that keeps what the model takes, rather than found on the model by the
                // property's name, which the generator does not always make from the field's.
                ReadValueNode node = new ReadValueNode(new JsonParseNode(property.Value));
                field(node);

                if (node.Value == null)
                {
                    throw Refused(
                        fieldPath,
                        $"could not be read as {model.GetType().Name}'s {property.Name}: the value has the wrong type, or is not one it accepts");
                }

                CheckValue(property.Value, node.Value, fieldPath);
            }
        }

        private void CheckValue(JsonElement given, object read, string path)
        {
            if (read is UntypedNode or IComposedTypeWrapper)
            {
                // Anything goes in the one, and the other is whichever of several types fitted: neither has fields to compare.
                return;
            }

            if (read is IParsable nested)
            {
                CheckObject(given, nested, path);
            }
            else if (read is IEnumerable items and not (string or byte[]))
            {
                // The reader makes an empty list of anything that is not an array, which sent on could clear what is stored.
                if (given.ValueKind != JsonValueKind.Array)
                {
                    throw Refused(path, "should be a list");
                }

                CheckArray(given, items, path);
            }
        }

        private void CheckArray(JsonElement given, IEnumerable read, string path)
        {
            JsonElement[] entries = given.EnumerateArray().ToArray();
            object?[] values = read.Cast<object?>().ToArray();

            for (int index = 0; index < entries.Length; index++)
            {
                string entryPath = $"{path}[{index}]";

                if (entries[index].ValueKind == JsonValueKind.Null)
                {
                    continue;
                }

                object value = values[index] ?? throw Refused(entryPath, "could not be read: the value has the wrong type");
                CheckValue(entries[index], value, entryPath);
            }
        }

        private CommandException Refused(string path, string reason)
        {
            return new CommandException($"{_origin.Possessive} {(path.Length == 0 ? "top level" : path)} {reason}.");
        }
    }
}
