using System.Text.Json.Nodes;

namespace EasyReasy.Commands
{
    /// <summary>
    /// How a host of tools names commands: as tool calls, <c>rooms_rename {"roomId":"…","name":"…"}</c>, so a message or a usage
    /// line tells an agent the call it can make.
    /// </summary>
    public sealed class ToolNaming : ICommandNaming
    {
        private const string BodyValueName = "JSON object";

        private readonly OfferedCommands _commands;

        /// <summary>
        /// Initializes the naming.
        /// </summary>
        /// <param name="commands">The commands offered as tools (<see cref="CommandCatalog{TContext}.Tools"/>).</param>
        public ToolNaming(IReadOnlyList<CommandDefinition> commands)
        {
            _commands = new OfferedCommands(commands);
        }

        /// <inheritdoc />
        /// <remarks>
        /// <c>rooms_update(roomId, name: &lt;text&gt;, [tag: &lt;tagId&gt;...], [archived: true])</c>: what is in brackets may be
        /// left out, and <c>...</c> takes a list.
        /// </remarks>
        public string Usage(CommandDefinition command)
        {
            IEnumerable<string> positionals = command.Positionals.Select(positional =>
                positional.Kind == ArgumentKind.Repeatable ? $"{positional.Name}..." : positional.Name);

            IEnumerable<string> flags = command.Flags.Select(flag =>
            {
                string argument = flag.Kind switch
                {
                    ArgumentKind.Switch => $"{Argument(flag)}: true",
                    ArgumentKind.Repeatable => $"{Argument(flag)}: <{ValueName(flag)}>...",
                    _ => $"{Argument(flag)}: <{ValueName(flag)}>",
                };

                return flag.IsRequired ? argument : $"[{argument}]";
            });

            return $"{ToolNames.ForCommand(command)}({string.Join(", ", positionals.Concat(flags))})";
        }

        /// <inheritdoc />
        public string Argument(CommandArgument argument)
        {
            return ToolNames.ForArgument(argument);
        }

        /// <inheritdoc />
        public string ValueName(CommandArgument argument)
        {
            return argument.Kind == ArgumentKind.Body ? BodyValueName : argument.ValueName;
        }

        /// <inheritdoc />
        public string Call(string command, params CallArgument[] arguments)
        {
            CommandDefinition definition = _commands.Find(command);
            string name = ToolNames.ForCommand(definition);

            if (arguments.Length == 0)
            {
                return name;
            }

            JsonObject call = new JsonObject();

            foreach (CallArgument given in arguments)
            {
                CommandArgument argument = OfferedCommands.FindArgument(definition, given);
                string property = ToolNames.ForArgument(argument);

                switch (argument.Kind)
                {
                    case ArgumentKind.Switch:
                        call[property] = true;
                        break;

                    case ArgumentKind.Repeatable:
                        if (call[property] is not JsonArray list)
                        {
                            list = new JsonArray();
                            call[property] = list;
                        }

                        list.Add(given.Value);
                        break;

                    case ArgumentKind.Body:
                        call[property] = JsonNode.Parse(given.Value ?? "null");
                        break;

                    default:
                        call[property] = given.Value;
                        break;
                }
            }

            return $"{name} {call.ToJsonString(CommandJson.WriterOptions)}";
        }
    }
}
