using System.Text.Json.Nodes;
using EasyReasy.Commands;

namespace SampleApplication
{
    /// <summary>
    /// The application's one command, run both from the command line and as a tool.
    /// </summary>
    internal sealed class GreetCommand : ICommand
    {
        private static readonly PositionalDefinition<string> Name = Positional.Required("name");
        private static readonly FlagDefinition<int?> Times = Flag.Optional("--times", "number", ArgumentTypes.Digits);

        public static readonly CommandDefinition<Greeter> Definition = new CommandDefinition<Greeter>
        {
            Command = "people greet",
            Summary = "Greet someone.",
            Offer = CommandOffer.CommandLineAndTool,
            Effect = CommandEffect.ReadOnly,
            Positionals = new PositionalDefinition[] { Name },
            Flags = new FlagDefinition[] { Times },
            Create = (arguments, greeter) => new GreetCommand(greeter, arguments.Get(Name), arguments.Get(Times) ?? 1),
        };

        private readonly Greeter _greeter;
        private readonly string _name;
        private readonly int _times;

        private GreetCommand(Greeter greeter, string name, int times)
        {
            _greeter = greeter;
            _name = name;
            _times = times;
        }

        public Task<CommandResult> ExecuteAsync(CancellationToken cancellationToken)
        {
            return Task.FromResult(CommandResult.FromNode(new JsonObject { ["greeting"] = _greeter.Greet(_name, _times) }));
        }
    }
}
