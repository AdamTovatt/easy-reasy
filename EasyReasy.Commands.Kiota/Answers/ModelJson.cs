using System.Text.Json.Nodes;
using Microsoft.Kiota.Abstractions.Serialization;
using Microsoft.Kiota.Serialization.Json;

namespace EasyReasy.Commands.Kiota
{
    /// <summary>
    /// Writes generated models with Kiota's own JSON writer, so fields and enum values are spelled as the API spells them.
    /// </summary>
    internal static class ModelJson
    {
        public static JsonNode? Of<T>(T model)
            where T : IParsable
        {
            return Written(writer => writer.WriteObjectValue(null, model));
        }

        public static JsonNode? Of<T>(IEnumerable<T> models)
            where T : IParsable
        {
            return Written(writer => writer.WriteCollectionOfObjectValues(null, models));
        }

        private static JsonNode? Written(Action<ISerializationWriter> write)
        {
            using JsonSerializationWriter writer = new JsonSerializationWriter();
            write(writer);

            using Stream content = writer.GetSerializedContent();
            return JsonNode.Parse(content);
        }
    }
}
