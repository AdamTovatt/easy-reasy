using System.Text.Json.Nodes;

namespace EasyReasy.Commands
{
    /// <summary>
    /// Lists commands with their usage, as JSON like everything else a CLI prints.
    /// </summary>
    internal sealed class HelpCommand : ICommand
    {
        private readonly string _about;
        private readonly IReadOnlyList<CommandDefinition> _commands;
        private readonly ICommandNaming _naming;

        public HelpCommand(string about, IReadOnlyList<CommandDefinition> commands, ICommandNaming naming)
        {
            _about = about;
            _commands = commands;
            _naming = naming;
        }

        public Task<CommandResult> ExecuteAsync(CancellationToken cancellationToken)
        {
            JsonNode?[] commands = _commands
                .Select(command => new JsonObject { ["usage"] = _naming.Usage(command), ["summary"] = command.Summary })
                .ToArray();

            return Task.FromResult(CommandResult.FromNode(new JsonObject { ["about"] = _about, ["commands"] = new JsonArray(commands) }));
        }
    }
}
