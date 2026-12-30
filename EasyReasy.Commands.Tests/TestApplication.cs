using System.Text.Json.Nodes;

namespace EasyReasy.Commands.Tests
{
    /// <summary>
    /// A small application's commands, built from a list the commands write what they did to.
    /// </summary>
    internal static class TestApplication
    {
        private static readonly PositionalDefinition<Guid> RoomId = Positional.Required("roomId", ArgumentTypes.Id);
        private static readonly FlagDefinition<string> Name = Flag.Required("--name", "text");
        private static readonly FlagDefinition<string> Failure = Flag.Required("--failure", "kind");

        public static readonly CommandDefinition<List<string>> Rename = new CommandDefinition<List<string>>
        {
            Command = "rooms rename",
            Summary = "Rename a room.",
            Offer = CommandOffer.CommandLineAndTool,
            Effect = CommandEffect.Changes,
            Positionals = new PositionalDefinition[] { RoomId },
            Flags = new FlagDefinition[] { Name },
            Create = (arguments, log) =>
            {
                Guid roomId = arguments.Get(RoomId);
                string name = arguments.Get(Name);

                return new DelegateCommand(_ =>
                {
                    log.Add($"{roomId} is {name}");
                    return CommandResult.FromNode(new JsonObject { ["roomId"] = roomId, ["name"] = name });
                });
            },
        };

        public static readonly CommandDefinition<List<string>> Rooms = Simple("rooms", CommandOffer.CommandLineAndTool, _ => new CommandResult("[]"));

        public static readonly CommandDefinition<List<string>> View = Simple(
            "rooms view", CommandOffer.ToolOnly, _ => new CommandResult("{}") { File = new CommandFile("a.png", "image/png", new byte[] { 1 }) });

        public static readonly CommandDefinition<List<string>> Export = Simple("logs export", CommandOffer.CommandLineOnly, _ => new CommandResult("{}"));

        public static readonly CommandDefinition<List<string>> Fail = new CommandDefinition<List<string>>
        {
            Command = "fail",
            Summary = "Fail in a way of one's choosing.",
            Offer = CommandOffer.CommandLineAndTool,
            Effect = CommandEffect.Destructive,
            Flags = new FlagDefinition[] { Failure },
            Create = (arguments, _) =>
            {
                string failure = arguments.Get(Failure);

                return new DelegateCommand(_ => throw (failure switch
                {
                    "refused" => new CommandException("The room is locked."),
                    "host" => new CommandException("The server's own token was refused by http://127.0.0.1:5000.") { IsForRemoteCaller = false },
                    "unreachable" => new HttpRequestException("Connection refused (127.0.0.1:5000)"),
                    "cancelled" => new TaskCanceledException("The call was cancelled."),
                    "timeout" => new TaskCanceledException("The request timed out."),
                    _ => new InvalidOperationException("Broken at /srv/app."),
                }));
            },
        };

        public static readonly CommandCatalog<List<string>> Catalog = new CommandCatalog<List<string>>(new[] { Rename, Rooms, View, Export, Fail });

        public static CommandDefinition<List<string>> Simple(string words, CommandOffer offer, Func<CancellationToken, CommandResult> run)
        {
            return new CommandDefinition<List<string>>
            {
                Command = words,
                Summary = $"Runs {words}.",
                Offer = offer,
                Effect = CommandEffect.ReadOnly,
                Create = (_, _) => new DelegateCommand(run),
            };
        }

        private sealed class DelegateCommand : ICommand
        {
            private readonly Func<CancellationToken, CommandResult> _run;

            public DelegateCommand(Func<CancellationToken, CommandResult> run)
            {
                _run = run;
            }

            public Task<CommandResult> ExecuteAsync(CancellationToken cancellationToken)
            {
                return Task.FromResult(_run(cancellationToken));
            }
        }
    }
}
