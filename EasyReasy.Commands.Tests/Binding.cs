using System.Text.Json;

namespace EasyReasy.Commands.Tests
{
    /// <summary>
    /// Gives a command its arguments through each front end, as its host does.
    /// </summary>
    internal static class Binding
    {
        public static readonly Guid Id = Guid.Parse("11111111-2222-3333-4444-555555555555");

        public static CommandArguments FromCommandLine(CommandDefinition<string> command, params string[] args)
        {
            CommandLineNaming naming = new CommandLineNaming("app", new[] { command });
            return Built(CommandBinder.Bind(command, CommandLineInput.Read(command, args, naming), naming, () => "context"));
        }

        public static CommandArguments FromToolCall(CommandDefinition<string> command, string argumentsJson)
        {
            ToolNaming naming = new ToolNaming(new[] { command });
            Dictionary<string, JsonElement>? arguments = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(argumentsJson);
            return Built(CommandBinder.Bind(command, ToolInput.Read(command, arguments, naming), naming, () => "context"));
        }

        /// <summary>
        /// A command taking just <paramref name="arguments"/>.
        /// </summary>
        public static CommandDefinition<string> Taking(params CommandArgument[] arguments)
        {
            return new CommandDefinition<string>
            {
                Command = "test",
                Summary = "A test command.",
                Offer = CommandOffer.CommandLineAndTool,
                Effect = CommandEffect.ReadOnly,
                Positionals = arguments.OfType<PositionalDefinition>().ToArray(),
                Flags = arguments.OfType<FlagDefinition>().ToArray(),
                Create = (given, _) => new BuiltCommand(given),
            };
        }

        private static CommandArguments Built(ICommand command)
        {
            return ((BuiltCommand)command).Arguments;
        }
    }
}
