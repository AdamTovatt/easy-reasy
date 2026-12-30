using System.Text.Json;
using System.Text.Json.Nodes;

namespace EasyReasy.Commands
{
    /// <summary>
    /// A tool's input schema, read off its command's definition. It only describes: a call is checked against the definition
    /// itself, so a client that ignores the schema gets no further than one that follows it.
    /// </summary>
    internal static class ToolSchema
    {
        public static JsonElement For(CommandDefinition command)
        {
            JsonObject properties = new JsonObject();
            JsonArray required = new JsonArray();

            foreach (CommandArgument argument in command.Arguments)
            {
                string name = ToolNames.ForArgument(argument);
                properties[name] = PropertyFor(argument);

                if (argument.IsRequired)
                {
                    required.Add(name);
                }
            }

            JsonObject schema = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = properties,
                ["additionalProperties"] = false,
            };

            if (required.Count > 0)
            {
                schema["required"] = required;
            }

            return JsonSerializer.SerializeToElement(schema);
        }

        private static JsonObject PropertyFor(CommandArgument argument)
        {
            switch (argument.Kind)
            {
                case ArgumentKind.Body:
                    return new JsonObject { ["type"] = "object", ["description"] = "The request body, as a JSON object." };

                case ArgumentKind.Switch:
                    return new JsonObject { ["type"] = "boolean" };

                case ArgumentKind.Repeatable:
                    JsonObject list = new JsonObject
                    {
                        ["type"] = "array",
                        ["items"] = new JsonObject { ["type"] = "string" },
                        ["description"] = argument.ValueName,
                    };

                    if (argument.IsRequired)
                    {
                        list["minItems"] = 1;
                    }

                    return list;

                default:
                    return new JsonObject { ["type"] = "string", ["description"] = argument.ValueName };
            }
        }
    }
}
