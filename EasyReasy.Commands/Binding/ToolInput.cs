using System.Text.Json;

namespace EasyReasy.Commands
{
    /// <summary>
    /// The tool-call front end: decodes a call's JSON properties into what was given for each declared argument. What it refuses
    /// is a property the command does not declare, or a value of a shape its argument does not take.
    /// </summary>
    internal static class ToolInput
    {
        public static CommandInput Read(
            CommandDefinition command, IEnumerable<KeyValuePair<string, JsonElement>>? arguments, ICommandNaming naming)
        {
            CommandInput input = new CommandInput();

            // A client that sends every optional argument, unset ones as null, means them left out.
            Dictionary<string, JsonElement> given = (arguments ?? Array.Empty<KeyValuePair<string, JsonElement>>())
                .Where(argument => argument.Value.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined))
                .ToDictionary(argument => argument.Key, argument => argument.Value, StringComparer.Ordinal);

            foreach (CommandArgument argument in command.Arguments)
            {
                string name = ToolNames.ForArgument(argument);

                if (given.TryGetValue(name, out JsonElement value))
                {
                    Decode(argument, value, input, reason => ArgumentRefusal.For(command, naming, $"{name} {reason}."));
                }
            }

            string? unknown = given.Keys.Except(command.Arguments.Select(ToolNames.ForArgument), StringComparer.Ordinal).FirstOrDefault();

            return unknown == null ? input : throw ArgumentRefusal.For(command, naming, $"Unknown argument '{unknown}'.");
        }

        private static void Decode(CommandArgument argument, JsonElement value, CommandInput input, Func<string, CommandException> refuse)
        {
            switch (argument.Kind)
            {
                case ArgumentKind.Switch:
                    if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    {
                        throw refuse($"is true or false, not {Describe(value)}");
                    }

                    if (value.GetBoolean())
                    {
                        input.SetSwitch(argument);
                    }

                    break;

                case ArgumentKind.Body:
                    // The object, or the object already written as a string, as some clients send it.
                    input.SetBody(argument, new InlineRequestBody(value.ValueKind switch
                    {
                        JsonValueKind.Object => value.GetRawText(),
                        JsonValueKind.String => TextOf(value),
                        _ => throw refuse($"is a JSON object, not {Describe(value)}"),
                    }));
                    break;

                case ArgumentKind.Repeatable when value.ValueKind == JsonValueKind.Array:
                    foreach (JsonElement entry in value.EnumerateArray())
                    {
                        input.AddValue(argument, OneValue(entry, refuse));
                    }

                    break;

                case ArgumentKind.Value or ArgumentKind.Repeatable:
                    // One value where a list is expected is a list of one.
                    input.AddValue(argument, OneValue(value, refuse));
                    break;

                default:
                    // The catalog refuses to offer a command taking a path as a tool, so no call reaches this.
                    throw new InvalidOperationException($"A tool call cannot give the {argument.Kind} argument {argument.Name}.");
            }
        }

        /// <summary>
        /// One value as text. A number or a boolean is taken as it is written, for a client that sends <c>2026</c> where the
        /// schema says <c>"2026"</c>.
        /// </summary>
        private static string OneValue(JsonElement value, Func<string, CommandException> refuse)
        {
            return value.ValueKind switch
            {
                JsonValueKind.String => TextOf(value),
                JsonValueKind.Number => value.GetRawText(),
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                _ => throw refuse($"takes one value, not {Describe(value)}"),
            };
        }

        private static string TextOf(JsonElement value)
        {
            return value.GetString() ?? throw new InvalidOperationException("A JSON string read as null.");
        }

        private static string Describe(JsonElement value)
        {
            return value.ValueKind switch
            {
                JsonValueKind.Array => "a list",
                JsonValueKind.Object => "an object",
                JsonValueKind.Number => "a number",
                JsonValueKind.True or JsonValueKind.False => "a boolean",
                JsonValueKind.Null => "null",
                _ => "a string",
            };
        }
    }
}
